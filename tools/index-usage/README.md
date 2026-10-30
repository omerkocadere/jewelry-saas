# Index usage

`index-usage.py` reads which indexes a database's queries actually read, from its Query Store plans, and writes
one row per index to `out/index-usage.csv` beside it. It is how #239 decided which indexes to drop (spec §9.5 of
`docs/superpowers/specs/2026-10-29-tenant-isolation-design.md`), and how the indexes that round could not judge are
decided 30 days after release.

```powershell
python tools/index-usage/index-usage.py test   # KuyumSmartTest → tools/index-usage/out/index-usage.csv
python tools/index-usage/index-usage.py prod   # PROD, read-only → the same file
```

- **Output:** `out/` is git-ignored (`.gitignore` beside the tool): the CSV is a database's index list and usage, and
  PROD's must never reach a commit in the shared working tree. `--out` writes elsewhere; keep it outside the repo.
- **Connection:** `ConnectionStrings__TestConnection` or `__ProdConnection` from `src/backend/Api/.env`
  (`--env` names another file). It stops if the connection names any database other than `KuyumSmartTest` or
  `KuyumSmart`, and it never prints the connection string; the password reaches `sqlcmd` through `SQLCMDPASSWORD`.
- **Read-only:** three constant `SELECT`s: the Query Store window, every plan with its executions, and `sys.indexes`.
  They are what make it read-only; `ApplicationIntent=ReadOnly` enforces nothing on a standalone server. Needs
  Python 3 and `sqlcmd` (the Go one or the ODBC one); output is UTF-8.
- **What counts as a read:** a plan operator that seeks, scans or looks up the index, once per plan, weighted by the
  plan's executions. The indexes an `INSERT`, `UPDATE` or `DELETE` maintains are `write_plans`, never reads.
  Statistics updates (`StatMan`) are left out, every one, and the run says how many: they read for the optimizer, not
  for the app (an automatic statistics update scans an index as any query would).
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
2. Judge every non-unique index the CSV shows unread, not only those the release's migration (`IndexAudit`) lists:
   a reader can move off an index between audits. A drop needs all five: no code reader; 0 reads in the CSV; not
   unique; not pinned by name in code or tests; not the index of a foreign key whose parent the code hard-deletes.
   Also re-check the migration's lists: the indexes judged later, and those read only before the release.
3. An index EF creates for a foreign key was kept in the first round, whatever its reads: EF's fluent API has no
   per-key opt-out. The route for one that meets all five is a subclass of `ForeignKeyIndexConvention` whose
   `CreateIndex` (protected virtual; it may return `null` in EF Core 10) returns `null` for the named foreign keys,
   put in place of the built-in one in `ApplicationDbContext.ConfigureConventions`. The other foreign keys keep their
   indexes.
4. For a declared `IsDeleted` index, or any index a statement may still want, replay that statement on
   KuyumSmartTest with `SET STATISTICS IO ON`, before and after a `DROP INDEX` inside a transaction that is rolled
   back. Drop only if no statement reads more.
5. Write the drops in one migration whose summary carries the table: index, the five conditions, the verdict.
