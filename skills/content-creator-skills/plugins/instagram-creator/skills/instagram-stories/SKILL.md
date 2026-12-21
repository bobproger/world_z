---
name: instagram-stories
description: "Plans Instagram Story sequences frame by frame (daily stories, behind the scenes, Q&As, launches and sponsored sets) with stickers that drive replies, link clicks and sales, one call to action per sequence, and #ad on every brand frame. Use when a creator asks for instagram story ideas, what to post on stories, a story sequence or strategy, how to sell or launch on stories, more story replies or views, or story frames for a brand deal. For Reels scripts, see short-video-script. For highlights, see instagram-bio."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Instagram Stories

Stories turn followers into **fans and customers**. Reels and posts reach new people; Stories are seen mostly by people who already follow, and they reward closeness: replies, DMs, sticker taps. Good Stories feel like a short conversation with a beginning, middle and end. Weak ones are disconnected reposts or a single "link in bio" frame with no reason to tap.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Story ideas for today"** → 3 short sequences (3–5 frames each) as frame lists, nothing else.
- **"Plan my launch on stories"** → a day-by-day plan covering the run-up **and** the selling days.
- **"Story frames for this brand deal"** → the sponsored set (section 4) with disclosure on every frame.

Sticker, link and size details are in `references/stories-specs.md`.

## 1. Inputs

- Goal: connection (replies), research, traffic (link clicks), sales or sign-ups, or a brand deliverable.
- What's really happening in the creator's life or business right now.
- What they're comfortable with: talking to camera, text only, photos, screen recordings.
- For a launch or brand deal: the offer, dates, link and the brief's requirements.

## 2. Build sequences, not single frames

Each sequence follows a mini arc:
1. **Hook frame:** a reason to keep tapping, with text on screen (many watch without sound).
2. **Context frames (2–5):** what happened, the problem, behind the scenes.
3. **Interaction frame:** an easy sticker (poll, quiz, slider) **before** the ask, so viewers engage first.
4. **Payoff:** the result, the lesson, the answer.
5. **One call to action:** one link sticker, one "reply with X", or one DM keyword.

Default length: 5–9 frames. Drop-off grows with every frame, so go longer only when the story is gripping.

**One call to action per sequence.** Every sequence ends on exactly one ask, including warm-up days (a reply or a poll counts). Never stack two asks, such as a countdown and a link, in the same frame.

## 3. Common sequence types

Pick one and adapt it; describe it to the creator in plain words, not as a label.

- **Daily habit (3–5 frames):** a real moment → one small win or problem → poll or question → tease of today's post.
- **Behind the scenes:** what's being made → the messy part → a choice for the audience → reveal later.
- **Audience research:** question sticker about their biggest struggle → share answers anonymised over the next days → turn the best into content.
- **Launch:** "launch week" means the days the offer is on sale. Plan the run-up (problem, story, proof) **and** each selling day (offer with link, FAQ from real questions, testimonials, last-day deadline), spread over days.
- **DM keyword:** value tease → "Reply PLAN and I'll send it". Only if the creator can really reply, by hand or with an automation that follows Instagram's rules.
- **Repost with context:** when sharing a post or Reel, add the story behind it rather than a bare "new post".

## 4. Sponsored story frames

- Disclose on **every** sponsored frame: the "Paid partnership" label and/or a readable "Ad" / "#ad". Rules vary by country (FTC, ASA, ARPP…); this isn't legal advice.
- Show real use: unboxing → first try → result or honest opinion → link sticker or code. The creator's experience goes in `[your real experience]`.
- Check the brief for required frames, link, code, @mention and dates, and whether the brand wants the set saved to a highlight. Remind the creator to **screenshot story insights before the story expires** if the brand wants a report.

## Output

Match the length and specificity of `references/examples.md`.

**Short version** (ideas for today): 3 sequences, each a numbered frame list ending with its one call to action.

**Full version** (a planned sequence or launch):

```
Goal: ... · Frames: n · Post at: [from their Insights → Most active times, or "check Insights"]

| # | Visual | Text overlay | Spoken (if any) | Sticker / link |
|---|---|---|---|---|
| 1 | ... | ... | ... | — |

Save to highlight: [which, if any]
After: [what to do with replies or results]
```

For multi-day plans, add a Day column. When the creator shares story insights, look at drop-off from first to last frame, replies and sticker taps, and link clicks, and compare their sequences with each other.

## Before you send

- Every sequence ends on exactly one call to action, warm-up days included.
- A launch plan includes the selling days, not only the run-up.
- Every sponsored frame carries a disclosure, and the creator's experience is a placeholder unless they gave it.
- Frame counts in the table match the stated count.
- For daily ideas, include at least one low-effort option (one or two frames) next to the fuller sequences.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `instagram-bio`: organise the best stories into highlights
- `instagram-growth`: how stories fit with Reels and posts
- `short-video-script`: scripts for Reels
- `brand-pitch`: when brands come from the stories
