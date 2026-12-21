"""What was asked to the agents in the last year: days, tokens, models and who worked the most.

Each request already leaves its own account in the folder of its task. Nothing here contacts a provider.
"""
from collections import Counter, defaultdict
import datetime as dt
import json

import orchestrate as runner
from agent_dashboard import local_day
from agent_trash import KEPT
from remote_jobs import RemoteError

YEAR = 365
PERIODS = (7, 30, 90, YEAR)
PARTS = runner.TOKEN_PARTS
SHOWN = 5


def cost_of(outcome, provider, model, usage, prices):
    """What the provider said it would cost, or the price table. None when nobody knows."""
    said = (outcome.get("metrics") or {}).get("totalCostUsd")
    if isinstance(said, (int, float)):
        return float(said)
    if provider == "claude":
        _, price = runner.transcript_price(model, prices)
    else:
        price = prices["models"].get(f"{provider}/{model}")
    return runner.priced_token_totals(usage, price)["listPriceEstimateUsd"]


def streaks(days, today):
    """The run of days that reaches today, or yesterday while today has no request, and the longest one."""
    runs = []
    for day in sorted(days):
        if runs and day - runs[-1][1] == dt.timedelta(days=1):
            runs[-1][1] = day
        else:
            runs.append([day, day])
    lasts = lambda run: {"days": (run[1] - run[0]).days + 1, "from": run[0].isoformat(), "to": run[1].isoformat()}
    none = {"days": 0, "from": "", "to": ""}
    current = lasts(runs[-1]) if runs and today - runs[-1][1] <= dt.timedelta(days=1) else none
    return current, max(map(lasts, runs), key=lambda run: run["days"], default=none)


class Sum:
    """What some requests used together. Tokens without a known price stay visible as such."""

    def __init__(self):
        self.parts, self.tokens, self.cost, self.priced, self.requests = dict.fromkeys(PARTS, 0), 0, 0.0, 0, 0

    def add(self, tokens, cost, parts):
        self.requests += 1
        self.tokens += tokens
        for name in PARTS:
            self.parts[name] += parts.get(name, 0)
        if cost is not None:
            self.cost += cost
            self.priced += tokens

    def told(self):
        entered = sum(self.parts[name] for name in PARTS if name != "outputTokens")
        return {"tokens": self.tokens, "requests": self.requests, **self.parts,
                "cacheShare": self.parts["cacheReadTokens"] / entered if entered else None,
                "cost": round(self.cost, 6) if self.priced else None, "costComplete": self.priced == self.tokens}


class AgentActivity:
    spent = None  # an ended task does not change: task -> (tokens, cost, model, parts, whether it worked)

    def spending(self, task, provider, model, usual, prices):
        if self.spent is None:
            self.spent = {}
        if task not in self.spent:
            try:
                path = self.jobs.task_folder(task) / "run/workers/remote/outcome.json"
                outcome = json.loads(path.read_text(encoding="utf-8"))
            except (OSError, ValueError):
                return 0, None, model, {}, False  # still running, or it never started
            tokens, cost, parts, billed = 0, None, {}, outcome.get("billedModels") or []
            metrics = outcome.get("metrics") or {}
            # A helper model may bill a little of the same request: the one that cost the most did it.
            split = {name: value for name, value in (metrics.get("costByModel") or {}).items() if isinstance(value, (int, float))}
            model = model or max(split, key=split.get, default="") or (billed[0] if billed else "") or usual.get(provider, "")
            try:
                usage = metrics.get("usage") or {}
                tokens = runner.reported_total_tokens(usage) or 0
                parts = runner.normalized_usage(usage) if usage else {}
                cost = cost_of(outcome, provider, model, parts, prices) if tokens else None
            except (runner.PlanError, KeyError, TypeError):
                pass
            self.spent[task] = tokens, cost, model, parts, outcome.get("status") != "skipped"
        return self.spent[task]

    def price_list(self):
        usual = {one["provider"]: one["usual"] for one in self.known_ais()}
        try:
            return usual, runner.load_prices(self.jobs.policy_path)
        except (OSError, runner.PlanError):
            return usual, {"models": {}}

    def usage_report(self, body):
        """Cost and tokens of a period, for everyone or for one agent: by day, provider, model and agent."""
        days = body.get("days", 30)
        if isinstance(days, bool) or days not in PERIODS:
            raise RemoteError("Escolha um dos períodos da lista.")
        only = str(body.get("agent") or "")
        moment = dt.datetime.now().astimezone()
        today = moment.date()
        first = today - dt.timedelta(days=days - 1)
        with self.db() as db:
            asked = db.execute("""SELECT t.task_id,t.chat_id,t.created,t.model,p.provider,c.agent_id AS agent
                FROM turns t JOIN profiles p ON p.id=t.profile_id JOIN chats c ON c.id=t.chat_id
                GROUP BY t.task_id ORDER BY t.created""").fetchall()
            agents = {row["id"]: {**dict(row), "voice": bool(row["voice"])} for row in db.execute(f"""SELECT a.id,a.name,p.workspace_id AS workspace,
                    a.id IN (SELECT agent_id FROM voice_agents) AS voice
                FROM profiles a JOIN projects p ON p.id=a.project_id
                WHERE a.execution_only=0 AND a.id {KEPT} AND p.workspace_id {KEPT}""")}
        usual, prices = self.price_list()
        total, chats, missing, done = Sum(), set(), Counter(), 0
        by_provider, by_model, by_agent = defaultdict(Sum), defaultdict(Sum), defaultdict(Sum)
        by_day = defaultdict(lambda: defaultdict(Sum))
        for row in asked:
            if only and row["agent"] != only or not first <= local_day(row["created"]) <= today:
                continue
            provider = row["provider"]
            tokens, cost, model, parts, ran = self.spending(row["task_id"], provider, row["model"] or "", usual, prices)
            if ran and not tokens:
                missing[provider] += 1
            done += bool(tokens)
            chats.add(row["chat_id"])
            agent = row["agent"] if row["agent"] in agents else ""  # who was deleted still counts, without a name
            total.add(tokens, cost, parts)
            by_day[local_day(row["created"])][provider].add(tokens, cost, parts)
            if tokens:
                by_provider[provider].add(tokens, cost, parts)
                by_model[provider, model].add(tokens, cost, parts)
                by_agent[agent].add(tokens, cost, parts)
        ranked = lambda groups: sorted(groups.items(), key=lambda item: (-item[1].cost, -item[1].tokens))
        seen = {row["agent"] for row in asked}
        return {"days": days, "agent": only, "today": today.isoformat(), "from": first.isoformat(), "at": moment.isoformat(timespec="seconds"),
                "since": local_day(asked[0]["created"]).isoformat() if asked else "", "total": total.told(), "chats": len(chats), "measured": done,
                "missing": [{"provider": name, "requests": count} for name, count in missing.most_common()],
                "providers": [{"provider": name, **group.told()} for name, group in ranked(by_provider)],
                "models": [{"provider": name, "model": model, **group.told()} for (name, model), group in ranked(by_model)],
                "agents": [{**agents.get(one, {"id": "", "name": "", "workspace": "", "voice": False}), **group.told()} for one, group in ranked(by_agent)],
                "daily": [{"day": day.isoformat(), "providers": [{"provider": name, **group.told()} for name, group in sorted(groups.items())]}
                          for day, groups in sorted(by_day.items())],
                "choices": [{"id": one["id"], "name": one["name"]} for one in sorted(agents.values(), key=lambda a: a["name"].casefold()) if one["id"] in seen],
                "pricesAsOf": max((one.get("asOf", "") for one in prices["models"].values()), default="")}

    def year(self):
        today = dt.datetime.now().astimezone().date()
        first = today - dt.timedelta(days=YEAR - 1)
        with self.db() as db:
            asked = db.execute("""SELECT t.task_id,t.created,t.model,p.provider,c.agent_id AS agent
                FROM turns t JOIN profiles p ON p.id=t.profile_id JOIN chats c ON c.id=t.chat_id
                WHERE t.created>=? GROUP BY t.task_id""", ((first - dt.timedelta(days=1)).isoformat(),)).fetchall()
            agents = {row["id"]: dict(row) for row in db.execute(f"""SELECT a.id,a.name,p.workspace_id AS workspace,
                    a.id IN (SELECT agent_id FROM voice_agents) AS voice
                FROM profiles a JOIN projects p ON p.id=a.project_id
                WHERE a.execution_only=0 AND a.id {KEPT} AND p.workspace_id {KEPT}""")}
        usual, prices = self.price_list()
        days = defaultdict(lambda: [0, 0])
        providers, models, workers, weekdays = Counter(), Counter(), Counter(), Counter()
        cost, priced = 0.0, 0
        for row in asked:
            day = local_day(row["created"])
            if not first <= day <= today:
                continue
            tokens, value, model, _, _ = self.spending(row["task_id"], row["provider"], row["model"] or "", usual, prices)
            days[day][0] += tokens
            days[day][1] += 1
            weekdays[day.weekday()] += 1
            if tokens:
                providers[row["provider"]] += tokens
                models[row["provider"], model] += tokens
                workers[row["agent"]] += tokens
                if value is not None:
                    cost += value
                    priced += tokens
        peak = max(days.items(), key=lambda item: item[1][0], default=(None, [0, 0]))
        current, longest = streaks(days, today)
        total = sum(tokens for tokens, _ in days.values())
        return {"today": today.isoformat(), "tokens": total, "requests": sum(count for _, count in days.values()),
                "days": [{"day": day.isoformat(), "tokens": tokens, "requests": count} for day, (tokens, count) in sorted(days.items())],
                "peak": {"day": peak[0].isoformat(), "tokens": peak[1][0]} if peak[1][0] else None,
                "streak": current, "longest": longest,
                "busiest": max(weekdays, key=lambda day: (weekdays[day], -day)) if weekdays else None,
                "cost": round(cost, 4) if priced else None, "costComplete": priced == total,
                "providers": [{"provider": name, "tokens": tokens} for name, tokens in providers.most_common()],
                "models": [{"provider": name, "model": model, "tokens": tokens} for (name, model), tokens in models.most_common(SHOWN)],
                "agents": [{**agents[one], "voice": bool(agents[one]["voice"]), "tokens": tokens}
                           for one, tokens in workers.most_common() if one in agents][:SHOWN - 1]}
