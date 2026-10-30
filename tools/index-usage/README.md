# Index usage

`index-usage.py` reads which indexes a database's queries actually read, from its Query Store plans, and writes
one row per index to `index-usage.csv`. It is how #239 decided which indexes to drop (spec §9.5 of
`docs/superpowers/specs/2026-10-29-tenant-isolation-design.md`), and how the indexes that round could not judge are
decided 30 days after release.

```powershell
python tools/index-usage/index-usage.py test                  # KuyumSmartTest
python tools/index-usage/index-usage.py prod --out prod.csv   # PROD, read-only
```

- **Connection:** `ConnectionStrings__TestConnection` or `__ProdConnection` from `src/backend/Api/.env`
  (`--env` names another file). It stops if the connection names any database other than `KuyumSmartTest` or
  `KuyumSmart`, and it never prints the connection string; the password reaches `sqlcmd` through `SQLCMDPASSWORD`.
- **Read-only:** three `SELECT`s, sent with `ApplicationIntent=ReadOnly`: the Query Store window, every plan with its
  executions, and `sys.indexes`. Needs Python 3 and `sqlcmd` (the Go one or the ODBC one); output is UTF-8.
- **What counts as a read:** a plan operator that seeks, scans or looks up the index, once per plan, weighted by the
  plan's executions. The indexes an `INSERT`, `UPDATE` or `DELETE` maintains are `write_plans`, never reads.
  Statistics updates (`StatMan`) are left out: they read for the optimizer, not for the app.
- **Renamed indexes:** a plan compiled before a rename names the old index. The run lists every name read that the
  database no longer has, with its executions, so those reads are not lost.

## Columns

`table, index, type, unique, pk, keys, incl` describe the index. `read_plans`, `read_queries` and `read_execs` count
the plans, queries and executions that read it; `seek_execs` and `scan_execs` split those executions by operator;
`last_read` is the last execution (UTC). `write_plans` counts the plans that maintain it. `filter` is its `WHERE`.

## The audit 30 days after release

The window is Query Store's (`stale_query_threshold_days`, 30 on PROD), so run it once 30 days have passed since the
release: every plan in the window then ran under the tenant filter's equality.

1. Run it against PROD, read-only.
2. For each index the release's migration (`IndexAudit`) lists as judged later, a drop needs all five:
   no code reader; 0 reads in the CSV; not unique; not pinned by name in code or tests; not the index of a foreign
   key whose parent the code hard-deletes. An index EF creates for a foreign key stays: EF has no per-key opt-out.
3. For a declared `IsDeleted` index, or any index a statement may still want, replay that statement on
   KuyumSmartTest with `SET STATISTICS IO ON`, before and after a `DROP INDEX` inside a transaction that is rolled
   back. Drop only if no statement reads more.
4. Write the drops in one migration whose summary carries the table: index, the five conditions, the verdict.
