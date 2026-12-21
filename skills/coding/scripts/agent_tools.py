"""Small per-task catalog. No arbitrary commands or cross-agent access. The network is only the services that the person connected."""
import json
from pathlib import Path
import sys

from agent_interactions import ask
from agent_memory import words
import agent_pc


def schema(properties, required=()):
    return {'type': 'object', 'properties': properties, 'required': list(required), 'additionalProperties': False}


TEXT = {'type': 'string'}
CATALOG = {
    'history.search': ('Pesquisar mensagens anteriores deste agente por palavras.', schema({'query': TEXT}, ['query'])),
    'history.read': ('Ler uma mensagem encontrada em páginas de até 12000 caracteres.', schema({'turn': TEXT, 'offset': {'type': 'integer'}}, ['turn'])),
    'memory.search': ('Buscar decisões e informações deste agente.', schema({'query': TEXT}, ['query'])),
    'memory.save': ('Guardar decisão pesquisável. Não modifica memórias fixadas pelo usuário.', schema({'text': TEXT}, ['text'])),
    'memory.delete': ('Excluir memória automática por id e revision; preserva o histórico.', schema({'id': TEXT, 'revision': {'type': 'integer'}}, ['id', 'revision'])),
}
TOOLS = [
    {'name': 'opus_tool_search', 'description': 'Descobrir ferramentas de histórico e memória e as ações dos serviços que a pessoa conectou, com seus parâmetros.', 'inputSchema': schema({'query': TEXT}, ['query'])},
    {'name': 'opus_tool_call', 'description': 'Executar ferramenta descoberta por opus_tool_search.', 'inputSchema': schema({'name': TEXT, 'arguments': {'type': 'object'}}, ['name', 'arguments'])},
    {'name': 'opus_plan', 'description': 'Mostrar no chat a lista de etapas de um trabalho com três ou mais etapas. Envie a lista inteira ao começar e a cada etapa concluída, com uma só em doing.', 'inputSchema': schema({'steps': {'type': 'array', 'maxItems': 20, 'items': schema({'text': TEXT, 'state': {'type': 'string', 'enum': ['pending', 'doing', 'done']}}, ['text', 'state'])}}, ['steps'])},
    {'name': 'opus_ask_user', 'description': 'Pedir informação no chat do Alvis e aguardar a resposta. Não concede permissões de arquivos ou rede.', 'inputSchema': schema({'question': TEXT, 'options': {'type': 'array', 'items': TEXT, 'maxItems': 8}}, ['question'])},
]


def check(definition, data):
    if set(data) - set(definition['properties']) or not set(definition['required']).issubset(data):
        raise ValueError('Consulte os parâmetros com opus_tool_search.')


class AgentTools:
    def __init__(self, path):
        self.runtime = json.loads(Path(path).read_text(encoding='utf-8'))

    def workspace(self):
        from agent_workspace import AgentWorkspace
        workspace = AgentWorkspace(self.runtime['policy'])
        if workspace.home.resolve() != Path(self.runtime['home']).resolve():
            raise ValueError('Contexto de execução inválido.')
        return workspace

    def agent_name(self):
        with self.workspace().db() as db:
            row = db.execute('SELECT name FROM profiles WHERE id=?', (self.runtime['agent'],)).fetchone()
        return row['name'] if row else ''

    def call(self, name, arguments):
        if not isinstance(arguments, dict):
            raise ValueError('Argumentos inválidos.')
        if name == "opus_approval" and self.runtime.get("hostedReview") in ("ask","auto"):
            payload=arguments.get("input")
            tool=arguments.get("tool_name")
            denied={"behavior":"deny","message":"Não autorizado no PC de destino."}
            if not isinstance(payload,dict) or not isinstance(tool,str) or not tool:
                return denied
            question="Autorizar esta ação do Claude?\n"+json.dumps([tool,payload],ensure_ascii=False)
            if len(question)>2000:
                return denied
            answer=ask(self.runtime,[dict(id="choice",question=question,options=["Permitir uma vez","Recusar"])],kind="approval")
            if not answer.get("cancelled") and answer.get("answers",{}).get("choice")=="Permitir uma vez":
                return {"behavior":"allow","updatedInput":payload}
            return denied
        if name == 'opus_ask_user':
            return ask(self.runtime, [{'id': 'question', 'question': arguments.get('question'), 'options': arguments.get('options', [])}])
        if name == 'opus_plan':  # the chat reads the list from the events of the provider
            if not isinstance(arguments.get('steps'), list):
                raise ValueError('Envie a lista de etapas.')
            return {'ok': True}
        def pc_allowed():
            workspace = self.workspace()
            with workspace.db() as db:
                options = workspace.agent_options(db, self.runtime['agent'])
                return options.get("allowPc",True) and options.get("autonomy")!="suggest"
        if name == 'opus_tool_search':
            query = words(str(arguments.get('query', '')))
            catalog = {**CATALOG, **(agent_pc.CATALOG if agent_pc.available(self.runtime) and pc_allowed() else {})}
            names = sorted(catalog, key=lambda key: len(query & words(key + ' ' + catalog[key][0])), reverse=True)
            selected = [key for key in names if query & words(key + ' ' + catalog[key][0])][:3]
            if any(key in agent_pc.CATALOG for key in selected):  # they only work together
                selected = [key for key in selected if key in CATALOG] + list(agent_pc.CATALOG)
            connected = self.workspace().connector_search(self.runtime['agent'], str(arguments.get('query', '')))
            if connected and not selected:
                names = []
            return {'tools': [*connected, *({'name': key, 'description': catalog[key][0], **({'inputSchema': catalog[key][1]} if key in selected else {})} for key in (selected or names))]}
        tool, data = arguments.get('name'), arguments.get('arguments')
        if name != 'opus_tool_call' or not isinstance(tool, str):
            raise ValueError('Ferramenta indisponível.')
        if not isinstance(data, dict):
            raise ValueError('Argumentos inválidos.')
        if tool in agent_pc.CATALOG:
            if not pc_allowed():
                raise ValueError("Controle do computador desativado para este agente.")
            check(agent_pc.CATALOG[tool][1], data)
            return agent_pc.use(self.runtime, tool, data, self.agent_name())
        if tool not in CATALOG:
            return self.workspace().connector_use(self.runtime, tool, data)
        check(CATALOG[tool][1], data)
        workspace = self.workspace()
        if self.runtime.get('private') and tool.startswith('memory.') and tool != 'memory.search':
            raise ValueError('Este pedido é privado; não salve memórias dele.')
        body = {**data, 'agent': self.runtime['agent'], 'chat': self.runtime['chat']}
        with workspace.db() as db:
            db.execute('BEGIN IMMEDIATE')
            project = workspace.project(db, self.runtime['project'], bool(self.runtime.get('remote')))
            body['operation'] = tool.split('.')[1]
            if tool.startswith('history.'):
                return workspace.history_action(db, project, body, bool(self.runtime.get('remote')))
            body['inclusion'] = 'searchable'
            result = workspace.memory_action(db, project, body, bool(self.runtime.get('remote')), actor='agent')
            result['hasMore'] = result['hasMore'] or len(result['memories']) > 5
            result['memories'] = result['memories'][:5]
            return result


def main():
    tools = AgentTools(sys.argv[1])
    for line in sys.stdin:
        request = {}
        try:
            request = json.loads(line)
            if 'id' not in request:
                continue
            method, params = request.get('method'), request.get('params') or {}
            if method == 'initialize':
                result = {'protocolVersion': params.get('protocolVersion', '2024-11-05'), 'capabilities': {'tools': {}}, 'serverInfo': {'name': 'alvis', 'version': '1'}}
            elif method == 'tools/list':
                result = {'tools': list(TOOLS)}
                if tools.runtime.get("hostedReview") in ("ask","auto"):
                    result["tools"].append(dict(name="opus_approval",description="Aprovação local do Claude Code",
                        inputSchema={"type":"object","properties":{"tool_name":TEXT,"input":{"type":"object"}},"required":["tool_name","input"]}))
            elif method == 'tools/call':
                try:
                    value = tools.call(params.get('name'), params.get('arguments', {}))
                    result = {'content': [{'type': 'text', 'text': json.dumps(value, ensure_ascii=False)}]}
                except Exception as error:
                    result = {'isError': True, 'content': [{'type': 'text', 'text': str(error)}]}
            elif method == 'ping':
                result = {}
            else:
                raise ValueError('Método indisponível.')
            reply = {'jsonrpc': '2.0', 'id': request['id'], 'result': result}
        except Exception as error:
            reply = {'jsonrpc': '2.0', 'id': request.get('id'), 'error': {'code': -32602, 'message': str(error)}}
        print(json.dumps(reply, ensure_ascii=True), flush=True)


if __name__ == '__main__':
    main()
