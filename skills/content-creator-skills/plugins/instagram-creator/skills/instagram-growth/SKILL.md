---
name: instagram-growth
description: "Diagnoses an Instagram account and builds a growth plan from how Instagram says ranking works and the creator's own Insights: reach to non-followers, sends and watch time, engagement rate, best time to post with a test, trial reels and a 30-day plan. Use when a creator asks how to grow on Instagram, about the instagram algorithm, the best time to post on instagram, why their Instagram reach, engagement or followers dropped, or wants an account audit. For views down with no platform named, see analytics-review. For the profile, see instagram-bio."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Instagram growth

Instagram has no single algorithm: each surface (Feed, Reels, Explore, Stories, search) ranks differently. Growth comes from **reaching non-followers** (Reels, Explore, trial reels, search) and **turning profile visits into follows**. Most "the algorithm hates me" problems are one of four things: an unclear niche, weak first seconds, content people don't send or save, or a profile that doesn't convert. Ground advice in what Instagram has said publicly (`references/ranking.md`) and in the creator's own Insights, never in hacks.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Best time to post on Instagram?"** → a starting window labelled as a starting point (their audience's evenings and lunch breaks, in the audience's time zone), then how to find their own in Insights → Total followers → Most active times, and a 2–3 week test. Nothing else.
- **"How does the algorithm work?"** → a short plain-language summary from the reference, then what it means for them.
- **"How do I grow?" / audit with numbers** → the full diagnosis and 30-day plan.
- **"Why are my views down?"** with no platform named or across several platforms → if the analytics-review skill is available, use it; otherwise follow section 2 for Instagram and ask which other platforms dropped.

Current limits (hashtags, carousel length, Reels length) and how trial reels work are in `references/ranking.md`.

## 1. Gather the data

From Insights (professional account), as available: followers now and 30/90 days ago; accounts reached and the % non-followers; for the last 10–20 posts the format, views or reach, likes, comments, shares, saves, follows and Reels watch time; profile visits and follows; Most active times; posting frequency; what changed recently. Screenshots work. With no data, give a 2-week collection plan and a lighter starting plan. Never invent their numbers.

## 2. Diagnose

Go through these in order and say which apply, with the evidence:
1. **Low reach to non-followers** → not being recommended: check originality (reposts and other apps' watermarks are deprioritised), the first 3 seconds, and niche clarity.
2. **Views but few shares and saves** → watchable but not useful or relatable enough; rework angles toward "send this to a friend who…" and reference value.
3. **Low Reels watch time** → weak hook or slow start.
4. **Good reach, few follows** → the profile doesn't convert or posts lack a clear promise; pin best posts, add a reason to follow at the end of Reels.
5. **Inconsistent posting or format chaos** → a sustainable cadence and 2–3 repeatable formats.
6. **Sudden drop** → check Settings → Account Status for restrictions before changing strategy, then what changed.

## 3. Engagement rate

Use one formula, name it, and compare the creator with their own past, never with internet averages:
- **By reach (recommended):** (likes + comments + shares + saves) ÷ reach × 100.
- **By followers (what brands often use):** (likes + comments) ÷ followers × 100.
Report the **median** of the last 10–20 posts so one viral post doesn't skew it.

## 4. The 30-day plan

Size it to the hours the creator really has:
- a weekly format mix that follows their data (e.g. Reels for reach, carousels for saves and shares, Stories most days for connection),
- 2–3 repeatable series inside the niche,
- **trial reels** to test new topics and hooks on non-followers, then share winners with followers,
- search: the niche keyword in the name field, captions and on-screen text; hashtags within the current limit and treated as a minor search aid,
- 1–2 collab posts with creators in an adjacent niche,
- a 15-minute weekly check: non-follower reach, shares per reach, Reels watch time, follows.

## Output

Match the length and specificity of `references/examples.md`.

**Short version** (best time, algorithm questions): 3–8 lines answering the question, then one line offering a full audit.

**Full version** (growth plan or audit):

```
Diagnosis
- [issue] — [evidence from their numbers]

Key numbers
| Metric | Now | Notes |
|---|---|---|
| Engagement rate (by reach, median) | ... | |
| Non-follower reach % | ... | |
| Shares per reach (median) | ... | |

Best time to post
[slots from their Insights + how to test]

30-day plan
| Week | Focus | Posts | Test |
|---|---|---|---|

Weekly check
[the 4 numbers to track and what to do if each is low]
```

## Before you send

- Every number in the diagnosis comes from the creator's data or is marked as missing.
- Any posting time is labelled as a starting point with a way to test it.
- Every week of the plan has one clear test, and the posts per week fit the hours they gave.
- Platform limits match the reference.

## With CreatorsJet (optional)

If the creator wants to turn growth into brand deals, their numbers belong in a media kit. With the connector, `CreatorsJet:social_list` shows the Instagram stats CreatorsJet already has.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `instagram-bio`: convert profile visits into follows
- `video-hooks`: stronger first seconds for Reels
- `short-video-script`: Reels scripts
- `instagram-carousel`: posts people save and share
- `analytics-review`: compare platforms and months
- `content-calendar`: plan the 30 days
