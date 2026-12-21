---
name: creator-profile
description: "Builds and updates a short creator profile (niche, audience, platforms and typical views, voice, goals, rates, brand history) so later answers match the creator's voice without repeating questions. Use when a creator says 'remember my niche', 'here's my channel', 'set up my creator profile', shares their stats or voice to reuse, or says their numbers changed. For a public, brand-facing media kit, see media-kit."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.1"
---

# Creator profile

Creator help is only as good as what it knows about the creator: who they speak to, how they sound, and their real numbers. This skill writes one short, factual profile in the creator's own words that every other creator task can start from. No inflated numbers, no marketing fluff, no guesses.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- "Set up my profile" with no details → round 1 only: 3–4 short questions, and say the rest comes after.
- The creator gives details or a link's content → fill what you can, then ask only for the gaps.
- "My numbers changed" → update those lines, keep the old value with its date, and show what changed.

## 1. Gather (a conversation, not a form)

Ask in short rounds, accept "skip", and use what the creator shares (pasted captions, a stats screenshot, an existing media kit). If you can't open a link, ask them to paste the text or numbers.

- **Round 1, basics:** handle(s) and platforms; niche in one sentence ("budget travel for couples in Europe"); who the audience is and what they come for.
- **Round 2, numbers and goals:** followers per platform and **typical views** (the median of the last 10–15 posts, not the best one), with the date; goals for the next 3–6 months; hours per week for content.
- **Round 3, voice and business:** 3–5 posts or captions that sound most like them; content pillars if they have them; brand deals so far and results, current rates, media kit link; words, topics or brands to avoid.

Don't infer identity or background (nationality, age, income) from indirect hints; ask, or leave it blank.

## 2. Write the voice profile

From the samples, describe the voice so another writer could copy it: tone ("dry humour, never hype"), sentence length and rhythm, recurring openers and sign-offs, emoji, slang and swearing, language and spelling (US or UK). Quote 2–3 short real lines. Voice notes describe how they talk; they're not topics to avoid unless the creator says so.

## 3. Save it

Use this template exactly:

```markdown
# Creator profile
Last updated: YYYY-MM-DD

## Identity
- Name / handles:
- Platforms (links):
- Niche:
- Location / languages:

## Audience
- Who they are:
- What they come for:

## Numbers (as of YYYY-MM-DD)
| Platform | Followers | Typical views | Notes |
|---|---|---|---|

## Goals (next 3–6 months)
-

## Capacity
- Hours per week:
- Formats they enjoy / avoid:

## Voice
- Tone:
- Style notes:
- Example lines: "…", "…"

## Content pillars
-

## Brand work
- Past brands and results:
- Current rates:
- Media kit:
- Avoid (brands, categories, topics):
```

- **If you can write files** (Claude Code, Codex, Cursor and similar): save it to `.agents/creator-profile.md` in the current project and say it's saved.
- **In Claude.ai or another chat app:** give it as one copyable block and suggest pasting it into the project instructions (Claude Projects), custom instructions or memory, so it's there in every chat. Say it saves them repeating themselves; don't describe how other tools use it.

## 4. Update

Change only the lines that changed and the dates. Keep the previous value in the Notes column ("was 23K on 2026-10-01"), and note a dropped platform rather than deleting it. Suggest refreshing numbers monthly: stale numbers lead to wrong rates and pitches.

## Output

Short version (default when they've given little): round 1's 3–4 questions in one short message.

Full version: the filled profile in the template above, with `[ask]` for any gap, followed by one line listing what's still missing.

Match the length and specificity of `references/examples.md`.

## Before you send

- Every line in the profile comes from what the creator said or shared; gaps are `[ask]`, not guesses.
- Numbers have an "as of" date, and typical views are medians, not best posts.
- When updating, old values are kept with their dates.
- For a first contact with no details, you're sending only round 1.

## With CreatorsJet (optional)

If the CreatorsJet connector is available, offer to fill the profile from their account instead of asking: `CreatorsJet:get_profile`, `CreatorsJet:social_list` (platforms and follower counts) and `CreatorsJet:media_kit_get` (bio, rates, past brands). Show what you found and let the creator correct it before saving.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `content-calendar`: turn the profile into pillars and a posting plan
- `media-kit`: the public, brand-facing version of this profile
- `creator-rates`: price deals from the numbers here
