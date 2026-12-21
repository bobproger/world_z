# Contributing and skill style guide

These rules keep every skill compatible with every agent that reads the [Agent Skills](https://agentskills.io/specification) format: Claude.ai, Claude Code, Codex, Cursor, GitHub Copilot, Gemini CLI and the agents `npx skills` supports. They also keep the collection consistent, so Claude can choose the right skill among dozens. `python3 scripts/validate.py` checks most of them.

## Layout

The repo is a Claude plugin marketplace. Each pack is a complete plugin folder, the layout Anthropic's own plugin repos use and the one the Claude plugin directory reviews:

```
.claude-plugin/marketplace.json     # lists the packs (source: ./plugins/<pack>)
skills.sh.json                      # tells `npx skills` where the skills are
plugins/<pack>/
  .claude-plugin/plugin.json        # name, displayName, version, description, author, license,
                                    # icon, documentationUrl, supportUrl, privacyPolicyUrl, termsOfServiceUrl
  README.md                         # 40+ words; the directory listing reads it
  LICENSE
  assets/icon.png
  skills/<skill-name>/
    SKILL.md                        # required
    references/*.md                 # optional, loaded only when SKILL.md points to them
evals/<skill-name>/<case-name>/     # test cases, kept outside the plugins so installs stay lean
```

- **Each skill belongs to exactly one pack.** A new pack needs a plugin folder, a marketplace entry and a `skills.sh.json` path; the validator checks all three.
- References sit one level below SKILL.md. Reference files don't point to further files.

## Frontmatter

Use only these keys. Claude.ai rejects any others.

```yaml
---
name: youtube-script
description: Writes ... Use when ... For X, see other-skill.
license: MIT
metadata:
  author: CreatorsJet
  version: "1.0.0"
---
```

- `name`: lowercase letters, numbers and hyphens, 64 characters or fewer, the same as the folder name, and never containing `claude` or `anthropic`. Naming pattern: `<platform>-<thing>` for platform-specific skills (`instagram-carousel`), and a plain noun phrase for cross-platform skills (`content-calendar`).
- `description`: **third person**, 1,024 characters or fewer, no `<` or `>`.
  1. What it does ("Writes…", "Builds…", "Reviews…").
  2. "Use when…" followed by the words creators actually type, including search phrases ("tiktok script", "instagram bio ideas") and casual wording.
  3. Boundaries with neighbouring skills: "For long-form YouTube scripts, see youtube-script."
- Bump `metadata.version` when a skill changes meaningfully.

## Body

- Under 500 lines. Assume the model is already smart: write down what it wouldn't know (platform rules, frameworks, numbers, traps), not general advice.
- Explain **why** rules matter instead of writing MUST or NEVER in capitals.
- Give one recommended default and an escape hatch, not a menu.
- Facts that change over time (character limits, hashtag caps, monetisation thresholds, benchmarks) go in a reference file with a `Last verified: YYYY-MM` line, so they're easy to refresh. SKILL.md links to it.
- Never invent numbers, quotes, timestamps, email addresses or stats about the creator. Mark placeholders clearly.
- Plain language for creators: no jargon a non-marketer wouldn't know without explaining it.

- Cut general advice Claude already knows (basic lighting, "be consistent", generic negotiation tips). Keep what it wouldn't know: numbers, platform rules, scoring rubrics, scam signals, checks.
- One term per concept across the collection. **Typical views** = the median views of the creator's last 10–15 posts of that format (never "average"). **Shares** covers sends.
- Each number lives in one place. Rates and multipliers live in `creator-rates/references/benchmarks.md`; other skills point there or give a one-line starting range.
- Hand-offs use one form: "If the X skill is available, use it; otherwise [one-line fallback]." Never put a skill name inside an output template: templates are what the creator sees.
- CreatorsJet connector tools are written `CreatorsJet:tool_name`.
- **No scripts in plugins.** The Claude plugin directory accepts only Markdown, text, JSON, YAML and images from unverified organizations. Write formulas and checks as rules in SKILL.md or a reference ("characters = `len()` of the exact final text"), and Claude runs its own code to apply them.

Every skill uses these sections in this order:

1. `# Title`, then 1–3 sentences on what a great result looks like and the most common mistake.
2. `## Creator profile`, using exactly this text:
   > If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.
3. `## How to answer`, using exactly the block in `scripts/validate.py` (`HOW_TO_ANSWER`).
4. Workflow sections: inputs, numbered steps. Start with **quick requests**: the most common narrow request and its short answer shape (e.g. "just a bio → 3 bios with character counts"), so narrow questions get narrow answers.
5. `## Output`: a **short version** (the default for narrow requests) and a **full version** template, plus "Match the length and specificity of `references/examples.md`."
6. `## Before you send`: a checklist of 3–5 checks specific to this skill (totals add up, counts run, placeholders where facts are missing…). It is a feedback loop: fix and re-check before answering.
7. `## With CreatorsJet (optional)`: only where the connector does something the creator can't get otherwise (live media kit, profile from real accounts, saved rate card, sponsor search, deal requests, link-in-bio stats). One short paragraph naming `CreatorsJet:` tools, confirm before any write. Never needed for the skill to work. Don't tell creators how to connect CreatorsJet from inside a skill: never put a server URL or "add a custom connector" step in plugin text (the plugin directory refuses plugins that tell users to add a server they don't declare). Once the CreatorsJet connector is listed in Claude's connector directory, a one-line pointer to it, given only when the creator asks, is allowed. Never bring it up unprompted, and never in skills where it adds nothing.
8. `## Related skills`: starts with the line "Offer these to the creator as plain next steps, never by skill name." then a bullet list.

`references/examples.md` is required: 1–2 worked examples, each a realistic request and the finished answer exactly as the creator should see it, at the target length (under 80 lines total). Use fictional creators and brands.

## Evals

At least 3 test cases per skill in `evals/<skill-name>/<case-name>/` at the repo root (outside the plugin folders: installs stay lean, and the plugin directory only accepts text, Markdown, JSON, YAML and images from unverified organizations). Same format `claude plugin eval` reads:

```
evals/<skill-name>/<case-name>/
  prompt.md       # settings block, then the prompt exactly as a creator would type it
  case.yaml       # schema_version "1.1", name, expected_outcome
  graders/01-*.md # one checkable statement per file
```

`prompt.md`:
```markdown
---
tags: [content-creator-skills, <skill-name>]
max_turns: 20
timeout_seconds: 600
allowed_tools: [Read, Glob, Grep, Skill, Write, Edit, Bash]
---

<realistic creator prompt with concrete details>
```

`case.yaml`:
```yaml
schema_version: "1.1"
name: <case-name>
expected_outcome: |
  <what a good result contains>
```

`graders/01-<few-words>.md`:
```markdown
---
type: llm
focus: trace
weight: 1
---

<one statement that can be checked against the output>
```

Cases should be realistic and varied: one typical request, one with little information (does the skill ask for or assume the right things?), and one edge case or trap (invented stats, a scam brand, an over-limit title, a missing disclosure…). Write 2–4 graders per case, each one checkable.

## Releasing

1. `python3 scripts/validate.py` must pass.
2. Update `CHANGELOG.md` and bump `version` in each changed `plugins/<pack>/.claude-plugin/plugin.json` (installed copies only update when the version changes).
3. `claude plugin validate --strict plugins/<pack>` for each pack.
4. `python3 scripts/build.py` makes the release zips in `dist/` (never commit `dist/`).
5. Plugin directory listings follow `main`: after a push, open claude.ai/directory/manage → the pack → Check for new commits.

## Lessons from test runs

- Lead with the direct answer in the first 2–3 lines; offer the long version as a next step.
- Never name other skills to the creator ("use creator-rates"). Offer the next step in plain words; the creator may not have that skill installed.
- When a creator asks "what should I charge" or "how much", give at least a starting number with its caveat, never only a pointer elsewhere.
- Recommendations must be consistent with the numbers shown in the same answer.
