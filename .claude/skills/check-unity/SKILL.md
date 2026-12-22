---
name: check-unity
description: Compile Laser Slice in the running Unity Editor and check the scripts against the coding conventions. Use after finishing any C# change, before telling the user it works.
---

# Check Unity

Run from the project root. Always pass `--project-path "$PWD"`: other projects' Editors may be open at the same time.

1. Check the Editor is free:

   ```bash
   unity command editor status --caller plugin --skill check-unity --project-path "$PWD" --format json
   ```

   If `playMode` is not `stopped`, do not recompile. Tell the user and wait.

2. Compile:

   ```bash
   unity recompile --project-path "$PWD" --format json
   ```

3. Check conventions. This also covers files changed through the shell, which the edit hook does not see:

   ```bash
   find Assets/Scripts Assets/Tests -name '*.cs' -exec .claude/hooks/check-conventions.sh {} + 2>&1
   ```

   A "No such file or directory" for a folder that does not exist yet is fine.

4. Fix errors caused by your change and repeat. Report anything unrelated instead of fixing it.

This proves the code compiles, not that it plays correctly. Say so, and list any Editor steps the user still has to do.
