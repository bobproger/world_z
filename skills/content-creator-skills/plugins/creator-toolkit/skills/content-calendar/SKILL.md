---
name: content-calendar
description: "Plans what a creator should post: today's or this week's post ideas, content pillars, and a realistic calendar built around the hours they really have, with dated hooks, a batch-filming plan and a CSV for Notion or Sheets. Use when a creator asks what should I post today or this week (any or no platform), for a content calendar, content plan, posting schedule, content pillars, monthly content ideas, or says they've run out of ideas without naming a platform. For YouTube-only video ideas, see youtube-video-ideas. For Story frames, see instagram-stories."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Content pillars and calendar

Creators rarely fail from a lack of ideas. They fail from inconsistency and burnout. A good plan is **sustainable first**: it fits the hours the creator really has and groups filming into batches. An over-ambitious plan is worse than none.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## 1. Quick requests

- **"What should I post today / this week?"** → 3 post ideas, each with platform and format, a ready hook line, and one line on why it fits now (a pillar that's been quiet, a seasonal moment, a format that worked for them). If you know nothing about the creator, give 3 ideas labelled as examples and ask for their niche in one line.
- **"Help me with content pillars"** → the pillars only (step 3), not a calendar.
- **A calendar for a period** → the full workflow below.

## 2. Inputs (one message, accept partial answers)

Niche and audience, platforms, **hours per week they can really spend** (the constraint that matters most), goal for the period, what has worked before, and dates that matter (launches, holidays, booked sponsored deliverables). If you assume anything (currency, time zone, start date), list the assumptions in one line.

## 3. Content pillars

Define **3–5 pillars**. For each one:
- name and one-line purpose (what the audience gets),
- its job: **reach** (shareable, broad), **trust** (depth, expertise, story) or **conversion** (product, offer, brand-friendly),
- 2–3 repeatable **series formats** ("Sunday reset", "$50 vs $500", "Myth Monday"). Series cut idea fatigue and build a habit in the audience,
- why it fits this creator (their real expertise or life, not "trending").

Start from roughly 40% reach, 40% trust, 20% conversion and adjust to the goal. If brand deals are a goal, make at least one pillar naturally brand-friendly (routines, product use, reviews) and add sponsor-readiness steps to the plan: a media kit, a business email, a short list of brands to pitch, the first pitches.

## 4. Cadence

Turn the weekly hours into output, using these starting estimates until the creator gives their real times: quick talking-head short 30–60 min, edited short with B-roll 1.5–3 h, carousel 1–2 h, long YouTube video 8–20 h. Recommend **one core format** with the rest repurposed from it (one long video → 3–5 shorts and a carousel). If the request doesn't fit the hours, show the estimate that proves it and propose the cadence that does. Hour estimates must add up to any total you state, and the weekly post count in the calendar must match the cadence you recommend.

## 5. The calendar

One row per post, in date order (open slots included in order):

| Date | Day | Platform | Pillar | Format | Hook / working title | CTA |
|---|---|---|---|---|---|---|

- A real hook for each slot, not "post about skincare".
- No pillar disappears for more than a week. Keep organic posts around booked sponsored deliverables.
- Leave **1 open slot a week** for trends and things that come up.

Then a **batch plan**: 1–2 filming sessions and 1 editing session a week, grouping what needs the same setup, outfit or location.

## Output

Short version (today / this week):

```
1. [Platform · format] "[hook]" — [why now, one line]
2. …
3. …
```

Full version (a period): pillars (short table), the calendar table, the batch plan. Then offer as next steps, unless asked: a CSV with exactly the same rows (UTF-8, dates as `YYYY-MM-DD`, ready for Notion, Google Sheets or Airtable; write the file if you can create files), the hours breakdown, and a monthly review routine (which pillar earned the most shares, saves and follows; what to cut; one new series to test).

Match the length and specificity of `references/examples.md`.

## Before you send

- The weekly post count in the calendar matches the recommended cadence, and every hour total adds up.
- Every slot has a real hook, every date falls on the stated weekday, and rows are in date order.
- Assumptions (currency, time zone, start date) are listed if you made any.
- The plan serves the creator's stated goal, and anything you made up about them is a `[placeholder]`.
- Every slot has a hook, open slots included (a suggested one they can swap), and hours in the batch plan match the cadence you set.

## With CreatorsJet (optional)

If the CreatorsJet connector is available and brand deals are a goal, offer to check that the creator's media kit reflects their pillars and best recent posts with `CreatorsJet:media_kit_get` (read only; confirm before any change).

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `creator-profile`: niche, audience and goals the plan builds on
- `video-repurposing`: fill slots from one long video
- `analytics-review`: decide what to keep next month
