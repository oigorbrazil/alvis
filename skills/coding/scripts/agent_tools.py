"""Small per-task catalog. No arbitrary commands, network or cross-agent access."""
import json
from pathlib import Path
import sys

from agent_interactions import ask
from agent_memory import words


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
    {'name': 'opus_tool_search', 'description': 'Descobrir ferramentas locais de histórico e memória com seus parâmetros.', 'inputSchema': schema({'query': TEXT}, ['query'])},
    {'name': 'opus_tool_call', 'description': 'Executar ferramenta local descoberta por opus_tool_search.', 'inputSchema': schema({'name': TEXT, 'arguments': {'type': 'object'}}, ['name', 'arguments'])},
    {'name': 'opus_ask_user', 'description': 'Pedir informação no chat do Opus e aguardar a resposta. Não concede permissões de arquivos ou rede.', 'inputSchema': schema({'question': TEXT, 'options': {'type': 'array', 'items': TEXT, 'maxItems': 8}}, ['question'])},
]


class AgentTools:
    def __init__(self, path):
        self.runtime = json.loads(Path(path).read_text(encoding='utf-8'))

    def call(self, name, arguments):
        if not isinstance(arguments, dict):
            raise ValueError('Argumentos inválidos.')
        if name == 'opus_ask_user':
            return ask(self.runtime, [{'id': 'question', 'question': arguments.get('question'), 'options': arguments.get('options', [])}])
        if name == 'opus_tool_search':
            query = words(str(arguments.get('query', '')))
            names = sorted(CATALOG, key=lambda key: len(query & words(key + ' ' + CATALOG[key][0])), reverse=True)
            selected = [key for key in names if query & words(key + ' ' + CATALOG[key][0])][:3]
            return {'tools': [{'name': key, 'description': CATALOG[key][0], **({'inputSchema': CATALOG[key][1]} if key in selected else {})} for key in (selected or names)]}
        if name != 'opus_tool_call' or arguments.get('name') not in CATALOG:
            raise ValueError('Ferramenta indisponível.')
        tool, data = arguments['name'], arguments.get('arguments')
        if not isinstance(data, dict):
            raise ValueError('Argumentos inválidos.')
        definition = CATALOG[tool][1]
        if set(data) - set(definition['properties']) or not set(definition['required']).issubset(data):
            raise ValueError('Consulte os parâmetros com opus_tool_search.')
        from agent_workspace import AgentWorkspace
        workspace = AgentWorkspace(self.runtime['policy'])
        if workspace.home.resolve() != Path(self.runtime['home']).resolve():
            raise ValueError('Contexto de execução inválido.')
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
                result = {'protocolVersion': params.get('protocolVersion', '2024-11-05'), 'capabilities': {'tools': {}}, 'serverInfo': {'name': 'opus-agent', 'version': '1'}}
            elif method == 'tools/list':
                result = {'tools': TOOLS}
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
