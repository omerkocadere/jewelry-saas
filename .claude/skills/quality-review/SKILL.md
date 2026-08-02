---
name: quality-review
description: Use when the user wants a file (or PR) reviewed for bugs, simplification, and modern/best-practice adherence all at once — a whole-file quality review, not just a diff.
---

Run `/code-review --fix <target>` (not `/code-review:code-review`) (no effort level — use whatever the session's current effort is), where `<target>` is whatever path/file/PR the user gave as an argument (default to the file currently open or discussed if none given). `--fix` applies the findings to the working tree, so every file the review touches gets its fix written, not just reported.

Add to the request, verbatim:

"Review the ENTIRE target file from the first line to the last — the whole file is the unit of review, NOT a diff. Do not restrict yourself to recently changed lines, staged/unstaged changes, or anything that appears in `git diff`; read and evaluate every function, branch, and block in the file even if it was never touched. A line not appearing in `git diff` does NOT make it lower priority — scrutinize unchanged code exactly as hard as changed code. Pre-existing issues on unmodified lines are explicitly in scope and must be reported and fixed, not discarded as 'not part of the change.' (If the target is a PR rather than a single file, apply this whole-file scope to each file the PR touches — review the full file, not only its diff hunks.)

Also evaluate adherence to modern best practices and current technology usage, and when fixing anything, prefer a full rewrite over a minimal patch — the result should read as modern, elegant, and best-practice, not patched around the old code.

While researching the target, you will likely open related files — callers, dependencies, shared services, configs. Treat issues found in those files as in scope, not as out-of-concept noise to discard: report every bug, deviation, or outdated pattern you actually find during research, regardless of which file it's in, with its own file path and line reference."
