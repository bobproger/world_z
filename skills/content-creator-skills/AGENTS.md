# Notes for coding agents working on this repo

- Read `CONTRIBUTING.md` before adding or editing a skill. It defines the frontmatter, sections, naming and eval format.
- Each pack is a complete plugin folder: `plugins/<pack>/` with `.claude-plugin/plugin.json`, README, LICENSE, icon and `skills/<skill>/`. Every skill belongs to exactly one pack.
- Run `python3 scripts/validate.py` after any change; it must pass. `claude plugin validate --strict plugins/<pack>` checks what the plugin directory checks. `python3 scripts/build.py` makes the release zips in `dist/` (never commit `dist/`).
- Keep scripts to the Python 3 standard library so they run in every agent sandbox.
