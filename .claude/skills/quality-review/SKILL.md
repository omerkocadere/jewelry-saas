---
name: quality-review
description: Shortcut for /code-review that also asks it to flag outdated/deprecated tech and best-practice deviations. Use whenever the user wants a file checked for bugs, simplification, and modern/best-practice adherence all at once.
---

Run `/code-review <target>` (no effort level — use whatever the session's current effort is), where `<target>` is whatever path/file/PR the user gave as an argument (default to the file currently open or discussed if none given). Add to the request: "also evaluate adherence to modern best practices and current technology usage, and when fixing anything, prefer a full rewrite over a minimal patch — the result should read as modern, elegant, and best-practice, not patched around the old code. While researching the target, you will likely open related files — callers, dependencies, shared services, configs. Treat issues found in those files as in scope, not as out-of-concept noise to discard: report every bug, deviation, or outdated pattern you actually find during research, regardless of which file it's in, with its own file path and line reference."
