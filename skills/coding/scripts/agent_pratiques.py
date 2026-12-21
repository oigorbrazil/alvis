"""Select Alvis workflows without executing user text, tools or external services."""
from pathlib import Path
import re
import unicodedata

LABELS = {"fast": "Rápido", "standard": "Inteligente", "rigorous": "Rigoroso"}
RISK = r"\b(migr\w*|banco de dados|producao|deploy\w*|credencia\w*|autentic\w*|seguranca|permiss\w*|exclu\w*|apag\w*|pagamento\w*|database|security|delete|production|rollback)\b"
BUG = r"\b(corrij\w*|corrig\w*|erro\w*|bug\w*|trav\w*|falh\w*|regress\w*|nao funciona|fix|debug\w*|broken|crash\w*)\b"
VISUAL = r"\b(tela\w*|layout|interface|visual|janela\w*|botoes|botao|fonte\w*|cores|dashboard|ui|css|formulario|screen|sidebar)\b"
CHANGE = r"\b(implement\w*|cri[ae]\w*|refator\w*|alter[eao]\w*|adicion\w*|integr[ae]\w*|desenvolv\w*|build|create|add|refactor|atualiz\w*|ajust\w*|incorpor\w*|migr\w*)\b"
PLAN = r"\b(planej\w*|plano de implementacao|plan|roadmap|escreva um plano|monte um plano)\b"
EXECUTE = r"\b(execut\w*|implement\w*|siga|retome|aplique|resume|run|follow)\b.{0,40}\b(plano|plan|etapas|tarefas)\b"
FEEDBACK = r"\b(feedback|sugestoes do revisor|comentarios d[oa] (pr|revis\w*)|review comments|recebi uma revisao)\b"
REVIEW = r"\b(revis\w*|review|audite|avali\w*|segunda opiniao|code review)\b"
DESIGN = r"\b(brainstorm\w*|ideias|alternativas|desenhe|arquitetura|projete|nova funcionalidade|design|prototipo)\b"

# Ordered by workflow phase. An explicit name is also a valid request in any mode.
PROTOCOLS = (
    "using-superpowers", "diagnosing-superpowers", "brainstorming",
    "systematic-debugging", "writing-plans", "using-git-worktrees",
    "executing-plans", "subagent-driven-development", "dispatching-parallel-agents",
    "test-driven-development", "writing-skills", "receiving-code-review",
    "requesting-code-review", "verification-before-completion",
    "finishing-a-development-branch",
)


def normalize(text):
    return "".join(c for c in unicodedata.normalize("NFKD", text.casefold()) if not unicodedata.combining(c))


def library():
    """The same module runs in the standalone skill and in Alvis' coding/scripts."""
    roots = [Path(__file__).resolve().parents[1]]
    roots.extend(Path.home() / client / "skills" / "alvis-pratiques" for client in (".agents", ".claude"))
    for root in roots:
        folder = root / "references" / "superpowers"
        if (folder / "using-superpowers" / "protocol.md").is_file():
            return folder
    return None


def read_protocol(name):
    if name not in PROTOCOLS:
        raise ValueError("Protocolo desconhecido")
    folder = library()
    if folder is None:
        raise FileNotFoundError("Biblioteca Superpowers indisponível")
    return (folder / name / "protocol.md").read_text(encoding="utf-8")


def _route(mode, text):
    def has(pattern):
        return re.search(pattern, text) is not None

    selected = {name for name in PROTOCOLS if has(r"\b" + name + r"\b")}
    bug, risk = has(BUG), has(RISK)
    execute = has(EXECUTE)
    plan = (has(PLAN) or has(r"\b(crie|faca|escreva|elabore|monte) (um |o )?plano\b")) and not execute
    change = has(CHANGE) and not plan and not execute
    feedback = has(FEEDBACK)
    skill = has(r"\b(skills?|pratiques)\b") and (change or has(r"\b(escrev\w*|test\w*|write|edit)\b"))
    routes = {
        "using-superpowers": has(r"\b(escolh\w*|selecion\w*|descobr\w*|qual|quais)\b.{0,40}\bskills?\b"),
        "diagnosing-superpowers": has(r"\b(sessao|session|superpowers|skill)\b") and
            has(r"\b(diagnos\w*|demor\w*|cust\w*|nao ativou|nao disparou|ignorou|repetiu|stuck)\b"),
        "brainstorming": has(DESIGN),
        "systematic-debugging": bug,
        "writing-plans": plan,
        "using-git-worktrees": has(r"\b(worktrees?|isolar a branch|isolamento git)\b"),
        "executing-plans": execute,
        "subagent-driven-development": has(r"\b(sub[- ]?agents?|subagentes?|delegue|delegar)\b"),
        "dispatching-parallel-agents": has(r"\b(paralel\w*|parallel|agentes independentes)\b"),
        "test-driven-development": has(r"\b(tdd|testes? de regressao|teste primeiro|test first)\b"),
        "writing-skills": skill,
        "receiving-code-review": feedback,
        "requesting-code-review": has(REVIEW) and not feedback,
        "verification-before-completion": has(r"\b(verifi\w*|valid[ae]\w*|verify|check)\b"),
        "finishing-a-development-branch": has(r"\b(merge|abra (um )?(pr|pull request)|finaliz\w* (a )?branch|conclu\w* (a )?branch|finish branch)\b"),
    }
    selected.update(name for name, match in routes.items() if match)
    if has(r"\b(sem (usar )?(subagentes?|delegar|agentes)|nao delegue|no subagents?|do not delegate)\b"):
        selected.difference_update(("subagent-driven-development", "dispatching-parallel-agents"))
    if mode in ("fast", "rigorous"):
        level = mode
    elif risk or len(re.findall(r"(?m)^\s*(?:[-*]|\d+[.)])\s+", text)) >= 4:
        level = "rigorous"
    elif selected or change or has(VISUAL) or len(text) > 320:
        level = "standard"
    else:
        level = "fast"

    if level != "fast":
        selected.add("verification-before-completion")
        if change and not (skill or bug or feedback):
            selected.add("brainstorming")
        if bug or change or execute:
            selected.add("test-driven-development")
        if level == "rigorous" and (bug or change or execute or risk) and not plan:
            if not execute:
                selected.add("writing-plans")
            selected.update(("using-git-worktrees", "requesting-code-review"))
    return level, tuple(name for name in PROTOCOLS if name in selected)


def select(mode, prompt):
    return _route(mode, normalize(prompt))[0]


def protocols(mode, prompt):
    return _route(mode, normalize(prompt))[1]


def guidance(mode, prompt, private=False):
    text = normalize(prompt)
    level, names = _route(mode, text)
    lines = ["Alvis Pratiques · " + LABELS[level] + ". Respeite o escopo e as permissões. "
             "Confira o resultado antes de afirmar sucesso e indique o que não verificou."]
    if level == "fast":
        lines.append("Resolva diretamente e use a verificação mínima pertinente.")
    else:
        lines.append("Em retomadas, confira o estado real. Revise o resultado contra o pedido.")
    if level == "rigorous" or re.search(RISK, text):
        lines.append("Antes de alterar, defina critérios de aceitação, riscos e reversão. Preserve o trabalho local.")
    if level == "rigorous":
        lines.append("Planeje por etapas verificáveis. Revise requisitos e qualidade separadamente. Registre lacunas.")
    if names:
        folder = library()
        lines.append("Só delegue, publique ou altere o Git com autorização. "
                     "Não transforme consultas em mudanças. Priorize o pedido e as regras do projeto.")
        if folder and all((folder / name / "protocol.md").is_file() for name in names):
            lines.append(f"Biblioteca Superpowers em {folder.as_posix()}. "
                         "Aplique as regras de alvis-pratiques.md na pasta acima. "
                         "Leia <nome>/protocol.md ao entrar em cada etapa aplicável. "
                         "Resolva superpowers:<nome> na mesma biblioteca, sem recursão. "
                         "Se faltar acesso, informe a limitação. Protocolos sugeridos: " + ", ".join(names) + ".")
        else:
            lines.append("Biblioteca Superpowers indisponível ou incompleta. Informe a limitação e use as orientações locais.")
    if "diagnosing-superpowers" in names:
        lines.append("Só consulte sessões explicitamente autorizadas e proteja dados pessoais.")
    if "brainstorming" in names:
        lines.append("Confira o que existe, compare alternativas e esclareça ambiguidades decisivas.")
    if "receiving-code-review" in names or "requesting-code-review" in names:
        lines.append("Confira sugestões com evidências concretas e diferencie requisitos de qualidade.")
    if "systematic-debugging" in names:
        lines.append("Antes de corrigir, reproduza a falha, localize a causa com evidências e valide a regressão.")
    if "test-driven-development" in names:
        lines.append("Para código, teste a falha esperada, implemente o mínimo, repita o teste e refatore.")
    if "writing-skills" in names:
        lines.append("Teste as instruções com e sem a skill e inclua casos em que ela não deve entrar.")
    if re.search(VISUAL, text):
        lines.append("Em mudanças visuais, inspecione a interface ou captura em janela ampla e estreita quando possível.")
    if re.search(r"\b(instalador|empacot\w*|release)\b", text):
        lines.append("Para versões do Alvis, use o fluxo oficial de empacotamento com limpeza após sucesso.")
    if private:
        lines.append("Pedido privado. Não registre conteúdo em memória, relatórios compartilhados ou arquivos de diagnóstico.")
    elif level != "fast":
        lines.append("No campo decisions do checkpoint, registre apenas preferências duráveis e soluções verificadas, sem segredos.")
    return " ".join(lines)


def main():
    import argparse
    import sys

    parser = argparse.ArgumentParser(description="Consulte os fluxos do Alvis Pratiques.")
    parser.add_argument("--mode", choices=("fast", "smart", "rigorous"), default="smart")
    parser.add_argument("--private", action="store_true")
    action = parser.add_mutually_exclusive_group()
    action.add_argument("--list", action="store_true")
    action.add_argument("--show", choices=PROTOCOLS)
    parser.add_argument("prompt", nargs="?")
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")
    if args.list:
        print("\n".join(PROTOCOLS))
    elif args.show:
        try:
            print(read_protocol(args.show))
        except OSError as error:
            parser.error(str(error))
    elif args.prompt:
        print(guidance(args.mode, args.prompt, args.private))
    else:
        parser.error("Informe o pedido, --list ou --show.")


if __name__ == "__main__":
    main()
