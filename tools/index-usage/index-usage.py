"""Per-index reads from a database's Query Store plans, joined to its index list (#239).

Read-only: three SELECTs (the database's name and Query Store window, every plan with its executions, every
index). An operator that seeks, scans or looks up an index is a read; the indexes an INSERT, UPDATE or DELETE
maintains count as write_plans, never as reads. Statistics updates (StatMan) are left out, every one of them: they
read an index for the optimizer, not for the app.

    python tools/index-usage/index-usage.py test [--out path.csv] [--env path/to/.env]

The CSV goes to tools/index-usage/out/ by default, which git ignores: it describes a database's indexes and use.

The connection comes from src/backend/Api/.env (ConnectionStrings__ProdConnection or __TestConnection); it is
never printed. How to read the output: README.md beside this file.
"""
import argparse, collections, csv, functools, os, pathlib, re, subprocess, sys, tempfile, xml.etree.ElementTree as ET

TARGETS = {"prod": ("ConnectionStrings__ProdConnection", "KuyumSmart"),
           "test": ("ConnectionStrings__TestConnection", "KuyumSmartTest")}
NS = "{http://schemas.microsoft.com/sqlserver/2004/07/showplan}"
READ_OPS = {"Index Seek", "Index Scan", "Clustered Index Seek", "Clustered Index Scan", "Key Lookup", "RID Lookup"}
NOT_OPERATORS = {"OutputList", "Warnings", "MemoryFractions", "RunTimeInformation", "RunTimePartitionSummary",
                 "InternalInfo"}

WINDOW_SQL = """SET NOCOUNT ON;
SELECT CONCAT(DB_NAME(), '|', o.actual_state_desc COLLATE DATABASE_DEFAULT, '|', o.stale_query_threshold_days, '|',
              (SELECT CONVERT(varchar(19), MIN(start_time), 120) FROM sys.query_store_runtime_stats_interval), '|',
              (SELECT CONVERT(varchar(19), MAX(end_time), 120) FROM sys.query_store_runtime_stats_interval))
FROM sys.database_query_store_options AS o;"""

# Every plan, marked 1 when its statement is a statistics update (StatMan), so the run can say how many it left out.
PLANS_SQL = """SET NOCOUNT ON;
SELECT CONCAT(p.plan_id, '|', p.query_id, '|', IIF(t.query_sql_text LIKE N'%StatMan(%', 1, 0), '|', s.execs, '|',
              CONVERT(varchar(19), s.last_exec, 120), '|',
              REPLACE(REPLACE(p.query_plan COLLATE DATABASE_DEFAULT, CHAR(13), ' '), CHAR(10), ' '))
FROM sys.query_store_plan AS p
JOIN (SELECT plan_id, SUM(count_executions) AS execs, MAX(last_execution_time) AS last_exec
      FROM sys.query_store_runtime_stats GROUP BY plan_id) AS s ON s.plan_id = p.plan_id
JOIN sys.query_store_query AS q ON q.query_id = p.query_id
JOIN sys.query_store_query_text AS t ON t.query_text_id = q.query_text_id;"""

INDEXES_SQL = """SET NOCOUNT ON;
SELECT CONCAT(t.name, '|', i.name, '|', i.type_desc COLLATE DATABASE_DEFAULT, '|', CAST(i.is_unique AS int), '|',
              CAST(i.is_primary_key AS int), '|', k.cols, '|', n.cols, '|',
              i.filter_definition COLLATE DATABASE_DEFAULT)
FROM sys.indexes AS i JOIN sys.tables AS t ON t.object_id = i.object_id
CROSS APPLY (SELECT STRING_AGG(c.name, ', ') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns AS ic
             JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
             WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0) AS k(cols)
CROSS APPLY (SELECT STRING_AGG(c.name, ', ') WITHIN GROUP (ORDER BY ic.index_column_id) FROM sys.index_columns AS ic
             JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
             WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 1) AS n(cols)
WHERE i.type > 0 AND t.is_ms_shipped = 0
ORDER BY t.name, i.name;"""


def connection(env_file, key, expected_db):
    if not pathlib.Path(env_file).is_file():
        sys.exit(f"no .env at {env_file}")
    text = pathlib.Path(env_file).read_text(encoding="utf-8-sig")
    match = re.search(rf"^{key}\s*=\s*(.+?)\s*$", text, re.M)
    if not match:
        sys.exit(f"{key} is not in {env_file}")
    parts = {}
    for pair in match[1].strip("\"'").split(";"):
        name, _, value = pair.partition("=")
        if name.strip():
            parts[name.strip().lower()] = value.strip()
    pick = lambda *names: next((parts[n] for n in names if parts.get(n)), None)
    server, database = pick("server", "data source"), pick("database", "initial catalog")
    if database != expected_db:
        sys.exit(f"stopped: {key} names database '{database}', expected '{expected_db}'")
    return server, database, pick("user id", "uid", "user"), pick("password", "pwd")


@functools.cache
def go_sqlcmd():
    """The Go sqlcmd writes UTF-8 and knows --version; the ODBC one needs -f 65001 for UTF-8."""
    return subprocess.run(["sqlcmd", "--version"], capture_output=True).returncode == 0


def query(conn, sql):
    """Runs one read-only batch through sqlcmd and returns its output lines, decoded as UTF-8."""
    server, database, user, password = conn
    with tempfile.TemporaryDirectory() as tmp:
        out = pathlib.Path(tmp) / "out.txt"
        args = ["sqlcmd", "-S", server, "-d", database, "-C", "-K", "ReadOnly", "-b", "-h", "-1", "-y", "0",
                "-t", "600", "-Q", sql, "-o", str(out)] + ([] if go_sqlcmd() else ["-f", "65001"])
        env = dict(os.environ)
        env.pop("SQLCMDINI", None)  # a startup script would run before the batch
        if user:  # the password travels in the environment, never on the command line
            args += ["-U", user]
            env["SQLCMDPASSWORD"] = password or ""
        else:
            args += ["-E"]
        result = subprocess.run(args, env=env, capture_output=True, text=True, encoding="utf-8", errors="replace")
        lines = out.read_text(encoding="utf-8", errors="replace").splitlines() if out.exists() else []
        if result.returncode != 0:
            sys.exit("sqlcmd failed:\n" + "\n".join(lines[-20:]) + result.stderr)
        return [line.rstrip() for line in lines if line.strip()]


def reads(plan_lines, database):
    usage = collections.defaultdict(lambda: {"plans": set(), "queries": set(), "execs": 0, "seek_execs": 0,
                                             "scan_execs": 0, "last": "", "write_plans": set()})
    bad = statman = 0
    for line in plan_lines:
        m = re.match(r"^(\d+)\|(\d+)\|([01])\|(\d+)\|([^|]*)\|(.*)$", line)
        if not m:
            continue
        if m[3] == "1":
            statman += 1
            continue
        plan_id, query_id, execs, last, xml = int(m[1]), int(m[2]), int(m[4]), m[5], m[6]
        try:
            root = ET.fromstring(xml)
        except ET.ParseError:
            bad += 1
            continue
        seen = set()
        for relop in root.iter(NS + "RelOp"):
            op = relop.get("PhysicalOp")
            # The operator's own element is the RelOp's first child that is not one of NOT_OPERATORS.
            element = next((c for c in relop if c.tag.replace(NS, "") not in NOT_OPERATORS), None)
            for obj in element.findall(NS + "Object") if element is not None else []:
                index, table = (obj.get("Index") or "").strip("[]"), (obj.get("Table") or "").strip("[]")
                # Another database's objects (msdb) and the engine's own (sys) are not ours to judge.
                if not index or obj.get("Database") != f"[{database}]" or obj.get("Schema") == "[sys]":
                    continue
                u = usage[(table, index)]
                if op not in READ_OPS:
                    u["write_plans"].add(plan_id)
                    continue
                if (table, index, op) in seen:
                    continue
                seen.add((table, index, op))
                if plan_id not in u["plans"]:
                    u["execs"] += execs
                u["plans"].add(plan_id)
                u["queries"].add(query_id)
                u["seek_execs" if "Seek" in op or "Lookup" in op else "scan_execs"] += execs
                u["last"] = max(u["last"], last)
    return usage, bad, statman


def main():
    repo = pathlib.Path(__file__).resolve().parents[2]
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("target", choices=TARGETS)
    parser.add_argument("--out", default=pathlib.Path(__file__).resolve().parent / "out" / "index-usage.csv")
    parser.add_argument("--env", default=repo / "src" / "backend" / "Api" / ".env")
    args = parser.parse_args()
    conn = connection(args.env, *TARGETS[args.target])

    database, state, keep_days, first, last = query(conn, WINDOW_SQL)[0].split("|")
    plan_lines = query(conn, PLANS_SQL)
    usage, bad, statman = reads(plan_lines, database)

    rows, known = [], set()
    for line in query(conn, INDEXES_SQL):
        table, index, kind, unique, pk, keys, incl, filt = (line.split("|", 7) + [""] * 8)[:8]
        known.add((table, index))
        u = usage.get((table, index))
        rows.append({"table": table, "index": index, "type": kind, "unique": unique, "pk": pk, "keys": keys,
                     "incl": incl, "read_plans": len(u["plans"]) if u else 0,
                     "read_queries": len(u["queries"]) if u else 0, "read_execs": u["execs"] if u else 0,
                     "seek_execs": u["seek_execs"] if u else 0, "scan_execs": u["scan_execs"] if u else 0,
                     "last_read": u["last"] if u else "", "write_plans": len(u["write_plans"]) if u else 0,
                     "filter": filt})
    pathlib.Path(args.out).parent.mkdir(parents=True, exist_ok=True)
    with open(args.out, "w", newline="", encoding="utf-8") as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)

    nonclustered = [r for r in rows if r["type"] == "NONCLUSTERED"]
    unread = [r for r in nonclustered if r["read_plans"] == 0]
    print(f"{database}: Query Store {state}, keeps {keep_days} days, intervals {first} to {last} UTC; "
          f"{len(plan_lines)} plans, {statman} of them statistics updates (left out), {bad} unparsable")
    print(f"{len(nonclustered)} nonclustered indexes, {len(unread)} read by no plan "
          f"({sum(r['unique'] == '0' for r in unread)} of them non-unique) -> {args.out}")
    # A plan compiled before a rename names the old index; its reads would otherwise vanish.
    missing = sorted(((t, i, u["execs"]) for (t, i), u in usage.items() if (t, i) not in known and u["plans"]),
                     key=lambda m: -m[2])
    for table, index, execs in missing:
        print(f"  read under a name the database no longer has: {table}.{index} ({execs} executions)")


if __name__ == "__main__":
    main()
