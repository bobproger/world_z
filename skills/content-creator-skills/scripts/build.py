"""Build the release downloads into dist/.

  dist/claude-ai/<skill>.zip      one zip per skill, for Claude.ai "Upload a skill"
  dist/plugins/pack-<pack>.zip    one zip per plugin folder, for Claude.ai "Upload plugin"

Plugin folders in plugins/<pack>/ are already complete Claude plugins (they are what
the marketplace installs and what the plugin directory reviews), so this only
packages them. Evals, caches and OS junk are left out of the zips.
Standard library only. Usage: python3 scripts/build.py
"""
import shutil
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DIST = ROOT / "dist"
SKIP_DIRS = {"evals", "__pycache__"}
SKIP_FILES = {".DS_Store", "Thumbs.db", "desktop.ini"}


def files_of(folder):
    for f in sorted(folder.rglob("*")):
        rel = f.relative_to(folder)
        if f.is_file() and not (set(rel.parts) & SKIP_DIRS) and f.name not in SKIP_FILES:
            yield f, rel


def main():
    plugins = sorted(d for d in (ROOT / "plugins").iterdir() if (d / ".claude-plugin" / "plugin.json").exists())
    if not plugins:
        sys.exit("No plugin folders found in plugins/.")
    if DIST.exists():
        shutil.rmtree(DIST)
    (DIST / "claude-ai").mkdir(parents=True)
    (DIST / "plugins").mkdir(parents=True)

    n_skills = 0
    for pdir in plugins:
        with zipfile.ZipFile(DIST / "plugins" / f"pack-{pdir.name}.zip", "w", zipfile.ZIP_DEFLATED) as z:
            for f, rel in files_of(pdir):
                z.write(f, rel)
        for sdir in sorted((pdir / "skills").iterdir()):
            if not (sdir / "SKILL.md").exists():
                continue
            with zipfile.ZipFile(DIST / "claude-ai" / f"{sdir.name}.zip", "w", zipfile.ZIP_DEFLATED) as z:
                for f, rel in files_of(sdir):
                    z.write(f, Path(sdir.name) / rel)
            n_skills += 1

    print(f"Built {n_skills} skill zips in dist/claude-ai and {len(plugins)} pack zips in dist/plugins")


if __name__ == "__main__":
    main()
