# Changelog

## 2.1.1 — 2026-11-30

- Skills no longer tell creators how to connect CreatorsJet (the plugin directory refuses plugin text that adds an undeclared server). The optional CreatorsJet sections still work when the connector is already connected.

## 2.1.0 — 2026-11-30

- Plugins are now text-only, as the Claude plugin directory requires: the bundled helper scripts (counter, quote calculator, transcript parser, YouTube checker, CSV summarizer) are replaced by written rules and formulas that Claude applies with its own code.
- Test cases moved out of the plugins into `evals/<skill>/<case>/`, so installs carry only what Claude uses.

## 2.0.1 — 2026-11-30

Fixes from the full v2 test run (81 cases, 387 checks: 98% with the skills vs 81% without):
- TikTok Shop scripts for health, beauty and supplement products rule out before/after and "detox"-style claims.
- Media kits keep the creator's exact wording about their audience; benchmarks say where they come from.
- Instagram bio character counts are taken on the final text; every Stories day ends with one ask; daily Story ideas include a quick option.
- Script runtimes come from the spoken words actually written; requested lengths are met with real copy; titles only describe what happens in the video.
- Content calendars give every slot a hook and keep hours consistent.
- Contract reviews always cover disclosure, indemnity and AI/likeness; payment chasers include invoice details; scam checks start with securing the account.

## 2.0.0 — 2026-11-30

- Repo renamed to **content-creator-skills**; marketplace name `content-creator-skills`.
- Each pack is now a complete plugin folder (`plugins/<pack>/`) with its own README, icon and directory listing fields, ready for the Claude plugin directory. `skills.sh.json` keeps `npx skills` working.
- 3 new skills: **comment-and-dm-replies** and **text-posts** (Creator Toolkit), **brand-deal-delivery** (Brand Deals). 27 skills in total.
- Every skill now has a worked example (`references/examples.md`), a short answer for quick requests, and a "Before you send" checklist.
- Shorter, sharper descriptions so each everyday request ("what should I post", "views down", "is this brand legit", "fix my bio") has one clear skill.
- Date-sensitive platform facts moved into dated reference files; general advice trimmed.
- tiktok-growth and tiktok-trends reworked; release pack zips renamed `pack-*.zip`.
- README rewritten for creators: Claude.ai install first, example prompts, FAQ, updating.

## 1.0.0 — 2026-11-30

First release: 24 skills in 5 packs (Creator Toolkit, YouTube, Instagram, TikTok, Brand Deals), each with test cases; validator and build scripts.

Tested on 72 cases (Sonnet answers, Opus grading): with skills 339/352 checks (96%) vs 285/352 (81%) without. Fixes from testing: shared "How to answer" rules, per-skill checks, corrected Instagram search claim, TikTok Shop market list.
