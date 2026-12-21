---
name: youtube-video-ideas
description: "Finds YouTube video ideas backed by evidence (the creator's own winners, outlier videos on peer channels, autocomplete and viewer questions), scored and ranked, each with a title and thumbnail seed. Use when a creator asks for YouTube video ideas, YouTube Shorts ideas, what to film next for their channel, or has run out of ideas for their YouTube channel (ideas, not scripts). For 'what should I post' across platforms or a posting plan, see content-calendar. For a brand-new channel concept, see youtube-channel-launch."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# YouTube video ideas

The best ideas aren't brainstormed, they're **found**: in what already works on the creator's channel, in videos that beat a channel's usual views, and in the exact questions viewers ask. A good idea bank lists ideas with real evidence of demand, a fit with the creator, and a clear title and thumbnail. Generic topics ("morning routine") and invented search volumes are the two things to avoid.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Give me 10 ideas" / "I'm out of ideas"** → a ranked table of the number asked for (default 10 long-form or 15 Shorts), the top 3 to film next, and one line on how to validate them.
- **"Shorts ideas"** → include at least one repeatable series format.

## 1. Inputs

Niche and target viewer · long-form, Shorts or both · how many ideas · their own data if they have it (top videos by views and by views per impression, and search terms from YouTube Analytics: traffic source "YouTube search" and the **Research** tab) · 3–5 peer channels · anything to avoid. With none of this, still answer: state your assumptions and label the ideas as not yet validated.

## 2. Find evidence

1. **Their own winners:** what the top videos share (topic, format, angle, length). Sequels, follow-ups and the same format on a new topic are the most reliable ideas.
2. **Outliers:** peer-channel videos with views far above that channel's typical views (roughly 3× or more). Note the angle, not just the topic.
3. **Search demand:** YouTube autocomplete on the core terms ("how to…", "…for beginners", "… vs", "best …"). It shows what people search, not volumes.
4. **Viewer questions:** comments, Reddit and forum threads, DMs. Recurring questions make strong search videos.
5. **Timing:** seasons, launches and news in the niche.

With web access, look directly; without it, give the creator a short checklist of where to look. Describe evidence in words ("asked in several comments on your last video"); never invent search volumes or view counts.

## 3. Score and rank

Score 1–5 each: **Demand** (evidence), **Fit** (only this creator could make it this way), **Packaging** (an obvious, honest title and thumbnail), **Effort** (5 = can film this week). Rank by Demand + Fit + Packaging, Effort as the tiebreaker, and sort the table by that total. Mark each idea **Search** (people look for it) or **Browse** (recommended, depends on packaging); a healthy bank mixes both.

A topic isn't an idea: "budget travel Japan" → "14 days in Japan for $1,200: every cost". Proven formats: tested it, X vs Y, beginner mistakes, best X for Y, how I [result] in [time], ranking, myth vs fact, challenge with stakes. Shorts: one idea per Short, a visual hook in the first second, ideally a repeatable series.

## Output

**Short version** (default): the ranked table and the top 3.

**Full version** (when they share data or ask for a bank):

```
## Idea bank: [channel]

| # | Idea (working title) | Type | Evidence | D | F | P | E | Total | Thumbnail seed |
|---|---|---|---|---|---|---|---|---|---|

## Top 3 to film next
1. ... (why now)

## Series to try
- ...

## How to check demand
[one or two lines: Research tab, autocomplete, peer outliers]
```

Offer a CSV for Notion or Google Sheets. If their analytics would sharpen the ideas, ask for it in one line at the end. Match the length and specificity of `references/examples.md`.

## Before you send

- The table is sorted by total score, and the top 3 are the highest totals.
- No search volume or view prediction appears that the creator didn't give.
- Every idea is an angle with a promise, not a bare topic, and has evidence in words or is marked as unvalidated.
- The answer says how to check demand (Research tab, autocomplete or peer outliers) and doesn't list sources you couldn't reach.

## With CreatorsJet (optional)

If the creator wants brand deals, flag ideas with a natural sponsor fit (a product in use, a review, a comparison). With the CreatorsJet connector, `CreatorsJet:sponsor_search_brands` can suggest brands for those ideas on plans that include the sponsor directory.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `youtube-title-thumbnail`: turn the top ideas into full packages
- `youtube-script`: script the chosen idea
- `youtube-seo`: optimise search ideas for publishing
- `short-video-script`: script Shorts ideas
- `youtube-channel-launch`: when the creator needs a channel concept, not just ideas
