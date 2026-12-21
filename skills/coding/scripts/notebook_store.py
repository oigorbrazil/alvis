"""Personal notebook, independent of the active project or agent. The Markdown in Second Brain is the only copy."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import re
import sqlite3
import uuid

from knowledge_library import brain, redirected, relative_note, review_transaction, atomic_write_text
from remote_jobs import RemoteError


def _read(path):
    raw = path.read_bytes()
    source = raw.decode("utf-8-sig").replace("\r\n", "\n")
    meta, text = brain.split_frontmatter(source)
    title = str(meta.get("title") or path.stem)
    if "\\" in title:
        try:
            title = json.loads('"' + title + '"')
        except ValueError:
            pass
    section = str(meta.get("notebook_folder", ""))
    return dict(id=path.name, title=title, text=text, folder=section, pinned=meta.get("pinned") == "true",
                archived=meta.get("status") == "arquivado", revision=hashlib.sha256(raw).hexdigest(),
                modified=int(path.stat().st_mtime * 1000)), source


def _save(path, source, title, text, pinned, archived, section):
    header = re.match(r"^---[ \t]*\n(.*?)^---[ \t]*(?:\n|\Z)", source, re.M | re.S)
    if not header:
        raise RemoteError("Revise os metadados desta nota no Cérebro.")
    fields = dict(title=json.dumps(title, ensure_ascii=False), pinned=json.dumps(pinned),
                  status="arquivado" if archived else "ativo",
                  updated=datetime.now(timezone.utc).date().isoformat())
    if section or re.search(r"^notebook_folder:", header[1], re.M | re.I):
        fields["notebook_folder"] = json.dumps(section)
    lines = []
    for line in header[1].splitlines():
        key = line.partition(":")[0].lower()
        lines.append(f"{key}: {fields.pop(key)}" if key in fields else line)
    lines.extend(f"{k}: {v}" for k, v in fields.items())
    if path.read_text(encoding="utf-8-sig") != source:
        raise RemoteError("A nota mudou. Reabra a versão atual antes de salvar.")
    atomic_write_text(path, "---\n" + "\n".join(lines) + "\n---\n" + text + "\n")
    return _read(path)[0]


def _files(folder, legacy):
    for path in folder.glob("*.md"):
        yield "", path
    # Old notebooks stay where they were so links from the vault don't break.
    if legacy.is_dir() and not redirected(legacy):
        for sub in legacy.iterdir():
            if re.fullmatch("[a-f0-9]{24}", sub.name) and not redirected(sub) and sub.is_dir():
                for path in sub.glob("*.md"):
                    yield sub.name + "/", path


def _folder_tree(path):
    if redirected(path):
        raise RemoteError("Índice de pastas redirecionado.")
    if not path.exists():
        return {}
    try:
        tree = json.loads(path.read_text(encoding="utf-8"))
        if not isinstance(tree, dict):
            raise ValueError()
        for key, item in tree.items():
            if not (re.fullmatch("[a-f0-9]{32}", key) and isinstance(item, dict)
                    and isinstance(item.get("name"), str) and isinstance(item.get("parent"), str)):
                raise ValueError()
            seen = set()
            while key:
                if key in seen or len(seen) >= 16:
                    raise ValueError()
                seen.add(key)
                key = tree[key]["parent"]
        return tree
    except (ValueError, KeyError, TypeError):
        raise RemoteError("O índice de pastas de Anotações está inválido. Os arquivos Markdown foram preservados.") from None


def _change_folder(path, legacy, data):
    # Stable IDs let a whole branch move without rewriting any Markdown or breaking vault links.
    tree = _folder_tree(path)
    op = data["op"]
    if op == "create-folder":
        if len(tree) >= 500:
            raise RemoteError("O caderno já tem 500 pastas.")
        key = uuid.uuid4().hex
    else:
        key = data.get("folder")
        if not isinstance(key, str) or key not in tree:
            raise RemoteError("Pasta não encontrada. Atualize o caderno.")
    if op == "remove-folder":
        if any(item["parent"] == key for item in tree.values()):
            raise RemoteError("Mova as subpastas antes de excluir.")
        for _, note in _files(path.parent, legacy):
            if not redirected(note) and note.is_file() and _read(note)[0]["folder"] == key:
                raise RemoteError("Mova as notas desta pasta, inclusive as arquivadas, antes de excluir.")
        del tree[key]
    else:
        parent = tree[key]["parent"] if op == "rename-folder" else data.get("parent", "")
        name = tree[key]["name"] if op == "move-folder" else data.get("name")
        if not isinstance(parent, str) or (parent and parent not in tree):
            raise RemoteError("Escolha uma pasta existente.")
        if not isinstance(name, str) or not 1 <= len(name.strip()) <= 90 or re.search(r"[/\\\x00-\x1f]", name):
            raise RemoteError("Use um nome de até 90 caracteres, sem barras ou quebras de linha.")
        name = name.strip()
        if any(k != key and item["parent"] == parent and brain.fold(item["name"]) == brain.fold(name)
               for k, item in tree.items()):
            raise RemoteError("Já existe uma pasta com esse nome aqui.")
        tree[key] = {"name": name, "parent": parent}
        for start in tree:
            depth = 0
            while start:
                depth += 1
                if depth > 16:
                    raise RemoteError("A pasta não pode ficar dentro de si mesma ou ter mais de 16 níveis.")
                start = tree[start]["parent"]
    atomic_write_text(path, json.dumps(tree, ensure_ascii=False, indent=2))
    return {"id": key}


def _notes(policy, data):
    root = brain.brain_path()
    if not root.is_dir() or redirected(root):
        raise RemoteError("Confira a pasta do Second Brain neste computador.")
    root = root.resolve()
    folder = root
    for component in ("10-Projetos", "alvis", "anotacoes"):
        folder /= component
        if redirected(folder):
            raise RemoteError("Pasta de notas redirecionada.")
    legacy = folder.parent / "agentes"
    op = data.get("op")
    catalog = folder / ".pastas.json"
    if op in ("create-folder", "rename-folder", "move-folder", "remove-folder"):
        with review_transaction(policy.parent / "second-brain-review.sqlite3"):
            return _change_folder(catalog, legacy, data)
    if op == "list":
        tree = _folder_tree(catalog)
        selected = data.get("folder")
        if selected is not None and (not isinstance(selected, str) or (selected and selected not in tree)):
            raise RemoteError("Esta pasta não existe mais. Selecione Todas as notas.")
        query = data.get("query", "")
        page = data.get("page", 0)
        if not isinstance(query, str) or len(query) > 300 or type(page) != int or not 0 <= page <= 10000:
            raise RemoteError("Busca inválida.")
        terms = brain.fold(query).split()
        entries = []
        has_archived = False
        for prefix, path in _files(folder, legacy):
            if redirected(path) or not path.is_file() or path.name.startswith("."):
                continue
            row, _ = _read(path)
            row["id"] = prefix + row["id"]
            has_archived |= row["archived"]
            if row["archived"] != (data.get("archived") is True):
                continue
            if row["folder"] not in tree:
                row["folder"] = ""
            if selected is not None and row["folder"] != selected:
                continue
            text = row.pop("text")
            if data.get("checklists") is True and not re.search(r"^- \[[ xX]\] ", text, re.M):
                continue
            if terms:
                haystack = brain.fold(row["title"] + " " + text)
                if not all(term in haystack for term in terms):
                    continue
            row["preview"] = " ".join(text.split())[:100]
            entries.append(row)
        entries.sort(key=lambda n: (n["pinned"], n["modified"], n["id"]), reverse=True)
        return {"entries": entries[page*30:page*30+30], "total": len(entries), "pageSize": 30,
                **({"folders": tree, "hasArchived": has_archived} if data.get("catalog") is True else {})}
    name = data.get("id", "")
    prefix = ""
    if isinstance(name, str) and op != "record" and re.fullmatch(r"[0-9a-f]{24}/[^/]+\.md", name):
        prefix, name = name.split("/")
        folder = legacy / prefix
        prefix += "/"
    if not isinstance(name, str) or "/" in name or "\\" in name or not name.endswith(".md"):
        raise RemoteError("Identificador de nota inválido.")
    relative = folder.relative_to(root).as_posix()
    if op == "read":
        row = _read(relative_note(root, relative + "/" + name))[0]
        return {**row, "id": prefix + name}
    if op not in ("record", "update"):
        raise RemoteError("Operação de nota inválida.")
    title, text = data.get("title", ""), data.get("text", "")
    if not isinstance(title, str) or len(title) > 180 or len(title.splitlines()) > 1 or not isinstance(text, str) or len(text) > 40000 or "\0" in text+title:
        raise RemoteError("Use até 180 caracteres no título e 40.000 no texto.")
    text = text.replace("\r\n", "\n").replace("\r", "\n")
    title = title.strip() or next((line.strip()[:80] for line in text.splitlines() if line.strip()), "")
    if not title:
        raise RemoteError("Escreva algo para salvar a nota.")
    pinned, archived = data.get("pinned", False), data.get("archived", False)
    if type(pinned) is not bool or type(archived) is not bool:
        raise RemoteError("Opções de nota inválidas.")
    with review_transaction(policy.parent / "second-brain-review.sqlite3"):
        section = data.get("folder", "")
        tree = _folder_tree(catalog)
        if not isinstance(section, str) or (section and section not in tree):
            raise RemoteError("Pasta de destino inválida. Atualize as notas.")
        if op == "record":
            if not re.fullmatch(r"[a-f0-9]{32}\.md", name):
                raise RemoteError("Identificador de nota inválido.")
            # A lost reply must never create a second note on retry.
            matches = list(folder.glob("*-" + name))
            if matches:
                saved = _read(relative_note(root, relative + "/" + matches[0].name))[0]
                if (saved["title"], saved["text"], saved["pinned"], saved["archived"], saved["folder"]) == (title, text, pinned, archived, section):
                    return saved
                raise RemoteError("Nota já salva. Confira a versão atual antes de editar.")
            stem = brain.slugify(title)[:34].rstrip("-") + "-" + name[:-3]
            path, source = brain.record_note(argparse.Namespace(
                brain=str(root), folder=relative, title=stem, type="nota", area="projetos",
                summary=text, related=[], write=True, tag=["alvis", "anotacao", "pessoal"]))
        else:
            path = relative_note(root, relative + "/" + name)
            current, source = _read(path)
            if "folder" not in data:
                section = current["folder"]
            if current["revision"] != data.get("revision"):
                raise RemoteError("A nota mudou em outro lugar. Salve uma cópia ou reabra a versão atual.")
        saved = _save(path, source, title, text, pinned, archived, section)
        return {**saved, "id": prefix + path.name}


def notebook(policy, data):
    try:
        return _notes(policy, data)
    except (brain.BrainError, OSError, UnicodeError, sqlite3.Error) as exc:
        raise RemoteError("Não foi possível acessar a nota. Confira o Second Brain no PC.") from exc
