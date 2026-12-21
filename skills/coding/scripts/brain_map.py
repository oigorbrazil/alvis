"""The Second Brain as a map: notes, the links between them and the subjects they form."""
from collections import Counter, defaultdict
import re

import brain

NOTES, TOPICS, LEAST = 1500, 8, 3  # notes in the map, subjects with a colour and notes that make a subject
LINK = re.compile(r"\[\[([^\]\n|#]+)|\]\(<?([^)>\n]+?\.md)(?:#[^)>\n]*)?>?\)", re.I)
TAGGED = 60  # a tag on more notes than this says little about any of them


def targets(text):
    return [(wiki or plain).replace("%20", " ").strip() for wiki, plain in LINK.findall(text)]


def key(name):
    name = name.replace("\\", "/").strip().strip("/").casefold()
    return name[:-3] if name.endswith(".md") else name


def resolve(rows):
    """Pairs of positions, once each, whichever note holds the link. An unknown name is left out."""
    paths, names = {}, {}
    for at, row in enumerate(rows):
        paths[key(row["id"])] = at
        for name in (row["id"].rsplit("/", 1)[-1], row["title"], *row.get("aliases", ())):
            names.setdefault(key(str(name)), at)
    pairs = set()
    for at, row in enumerate(rows):
        for target in row["targets"]:
            name = re.sub(r"^(?:\.{1,2}/)+", "", target)
            found = paths.get(key(name), names.get(key(name.replace("\\", "/").rsplit("/", 1)[-1])))
            if found is not None and found != at:
                pairs.add((min(at, found), max(at, found)))
    return sorted(pairs)


def subjects(count, weights):
    """Group what is more connected inside than outside (Louvain). The same notes always give the same groups."""
    member = list(range(count))
    while True:
        around, degree = defaultdict(Counter), Counter()
        for (a, b), weight in weights.items():
            around[a][b] += weight
            degree[a] += weight
            degree[b] += weight
            if a != b:
                around[b][a] += weight
        total, size = sum(degree.values()), len(set(member))
        group, inside = {node: node for node in sorted(set(member))}, Counter(degree)
        moved = bool(total)
        for _ in range(30):
            if not moved:
                break
            moved = False
            for node in group:
                near = Counter()
                for other, weight in around[node].items():
                    if other != node:
                        near[group[other]] += weight
                home = group[node]
                inside[home] -= degree[node]
                gain = {one: weight - degree[node] * inside[one] / total for one, weight in near.items()}
                best = min(gain, key=lambda one: (-round(gain[one], 9), one), default=home)
                if best != home and gain[best] > gain.get(home, -degree[node] * inside[home] / total) + 1e-9:
                    group[node], moved = best, True
                inside[group[node]] += degree[node]
        member = [group[one] for one in member]
        if len(set(member)) == size:
            return member
        joined = Counter()
        for (a, b), weight in weights.items():
            joined[tuple(sorted((group[a], group[b])))] += weight
        weights = joined


def topic_name(rows, inside, links, used):
    """The tag that says most about these notes; without tags, the most connected note."""
    here, overall = Counter(), Counter()
    for at, row in enumerate(rows):
        for tag in set(row["tags"]):
            overall[tag] += 1
            here[tag] += at in inside
    named = [tag for tag, count in here.items() if count >= 2 and tag not in used]
    if named:
        return min(named, key=lambda tag: (-here[tag] ** 2 / overall[tag], tag))
    return rows[max(sorted(inside), key=lambda at: links[at])]["title"]


def note_map(rows):
    """`rows` carry id, title, group, type, updated, tags, aliases and targets."""
    total = len(rows)
    rows = sorted(rows, key=lambda row: (row["updated"], row["id"]), reverse=True)[:NOTES]
    pairs = resolve(rows)
    links = Counter(at for pair in pairs for at in pair)
    weights = Counter({pair: 1.0 for pair in pairs})
    tagged = defaultdict(list)
    for at, row in enumerate(rows):
        for tag in set(row["tags"]):
            tagged[tag].append(at)
    for places in tagged.values():  # a shared tag brings notes together, much less than a link
        if 2 <= len(places) <= TAGGED:
            for place, a in enumerate(places):
                for b in places[place + 1:]:
                    weights[(a, b)] += .8 / len(places)
    groups = defaultdict(set)
    for at, group in enumerate(subjects(len(rows), weights)):
        groups[group].add(at)
    large = sorted((group for group in groups.values() if len(group) >= LEAST), key=lambda group: (-len(group), min(group)))[:TOPICS]
    topics, topic_of, used = [], {}, set()
    for place, inside in enumerate(large):
        name = topic_name(rows, inside, links, used)
        used.add(name)
        topics.append({"name": name.replace("-", " ").replace("_", " ") if " " not in name else name, "count": len(inside)})
        topic_of.update(dict.fromkeys(inside, place))
    return {
        "notes": [{"id": row["id"], "title": row["title"], "group": row["group"], "type": row["type"], "topic": topic_of.get(at, -1), "links": links[at]}
                  for at, row in enumerate(rows)],
        "links": [list(pair) for pair in pairs], "topics": topics, "total": total,
    }


class NoteMap:
    """Reads a note again only when it changed."""

    def __init__(self):
        self.known = {}

    def build(self, root):
        from knowledge_library import folder_names, note_paths, note_summary

        rows, known = [], {}
        for section, path in note_paths(root, folder_names(root)):
            try:
                state = path.stat()
                stamp = (state.st_mtime_ns, state.st_size)
                found = self.known.get(path)
                if not found or found[0] != stamp:
                    value = note_summary(root, path)
                    if value is None:
                        continue
                    row, meta = value
                    aliases = meta.get("aliases") or meta.get("alias") or []
                    found = stamp, {**row, "group": section, "tags": [str(tag) for tag in row["tags"]],
                                    "aliases": [str(one) for one in (aliases if isinstance(aliases, list) else [aliases])],
                                    "targets": targets(brain.split_frontmatter(path.read_text(encoding="utf-8-sig"))[1])}
            except (OSError, UnicodeError):
                continue
            known[path] = found
            rows.append(found[1])
        self.known = known
        return note_map(rows)
