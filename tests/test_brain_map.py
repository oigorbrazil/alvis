from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "skills/coding/scripts"))
import brain
import brain_map
from knowledge_library import KnowledgeLibrary


def row(name, targets=(), tags=(), updated="2026-12-01", **other):
    return {"id": f"00-Inbox/{name}.md", "title": name.title(), "group": "00-Inbox", "type": "nota", "updated": updated, "tags": list(tags), "targets": list(targets), **other}


class BrainMapTests(unittest.TestCase):
    def names(self, value):
        ids = [note["id"].rsplit("/", 1)[-1][:-3] for note in value["notes"]]
        return {tuple(sorted((ids[a], ids[b]))) for a, b in value["links"]}

    def test_link_forms(self):
        text = "[[uma]] [[pasta/duas|Duas]] [[três#Parte]] ![[quatro]] [cinco](../outra/cinco%20a.md#x) [site](https://example.com) [[ ]]"
        self.assertEqual(brain_map.targets(text), ["uma", "pasta/duas", "três", "quatro", "../outra/cinco a.md", ""])

    def test_links_by_name_path_title_and_alias_once_each(self):
        value = brain_map.note_map([
            row("a", ["b", "00-Inbox/c", "Dê", "apelido", "não existe", "a"]), row("b", ["a", "A"]), row("c"), row("d", title="Dê"), row("e", aliases=["Apelido"])])
        self.assertEqual(self.names(value), {("a", "b"), ("a", "c"), ("a", "d"), ("a", "e")})
        self.assertEqual(sorted(note["links"] for note in value["notes"]), [1, 1, 1, 1, 4])

    def test_subjects_follow_links_and_take_the_name_of_their_tag(self):
        rows = [row(f"{group}{at}", [f"{group}{other}" for other in range(at)], [tag, "comum"]) for group, tag in (("x", "horta-urbana"), ("y", "cinema")) for at in range(5)]
        rows[0]["targets"].append("y0")
        rows.append(row("solta"))
        value = brain_map.note_map(rows)
        topics = {note["title"]: note["topic"] for note in value["notes"]}
        self.assertEqual({topic["name"] for topic in value["topics"]}, {"horta urbana", "cinema"})
        self.assertEqual(len({topics[f"X{at}"] for at in range(5)}), 1)
        self.assertNotEqual(topics["X0"], topics["Y0"])
        self.assertEqual(topics["Solta"], -1)
        self.assertEqual(value, brain_map.note_map(list(reversed(rows))))

    def test_empty_and_limited(self):
        self.assertEqual(brain_map.note_map([]), {"notes": [], "links": [], "topics": [], "total": 0})
        with patch.object(brain_map, "NOTES", 2):
            value = brain_map.note_map([row("velha", updated="2020-01-01"), row("nova", ["velha"], updated="2026-01-02"), row("média", updated="2026-01-01")])
        self.assertEqual(([note["title"] for note in value["notes"]], value["links"], value["total"]), (["Nova", "Média"], [], 3))

    def test_service_reads_the_folder_and_notices_changes(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "00-Inbox").mkdir()
            one, two = root / "00-Inbox/uma.md", root / "00-Inbox/duas.md"
            one.write_text("---\ntitle: Uma nota\ntags: [horta]\n---\nVeja [[duas]].", encoding="utf-8")
            two.write_text("---\ntitle: Duas\nsource: \"[[uma]]\"\n---\nTexto.", encoding="utf-8")
            library = KnowledgeLibrary()
            with patch.object(brain, "brain_path", lambda: root):
                read = lambda: library.action({"kind": "notes", "action": "map"})["value"]
                self.assertEqual(self.names(read()), {("duas", "uma")})
                found = library.action({"kind": "notes", "action": "list", "query": "horta"})["value"]["found"]
                self.assertEqual(found, ["00-Inbox/uma.md"])
                self.assertIsNone(library.action({"kind": "notes", "action": "list"})["value"]["found"])
                one.write_text("---\ntitle: Uma nota\n---\nSem ligações aqui.", encoding="utf-8")
                self.assertEqual(read()["links"], [])
                two.unlink()
                self.assertEqual([note["title"] for note in read()["notes"]], ["Uma nota"])


if __name__ == "__main__":
    unittest.main()
