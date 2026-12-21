---
name: tiktok-growth
description: "Diagnoses why a TikTok account is stuck and builds a growth plan from the creator's own analytics: retention, shares, traffic sources, TikTok SEO, posting rhythm and a 30-day plan. Also answers narrow TikTok questions: best time to post, a TikTok bio, and Creator Rewards or LIVE eligibility. Use when a creator asks how to grow on TikTok, about the TikTok algorithm, TikTok SEO, best time to post on TikTok, their TikTok bio, or how to make money on TikTok. For views down across platforms, see analytics-review. For trends, see tiktok-trends."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# TikTok growth

TikTok tests every video on a small audience and pushes it further only if those viewers watch, rewatch, share and follow. Growth comes from **videos people finish and share** in a niche the For You feed can recognise, not from posting times or hacks. The most common mistake is changing everything at once after one flop: find the one or two levers that matter for this creator, from their own numbers.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## 1. Quick requests

Route narrow questions and answer only them:

| Request | Do this | Answer shape |
|---|---|---|
| "Best time to post?" | No universal hour exists. | A default window labelled as a starting point, then: check TikTok Studio → Analytics → Followers for their active hours, post near the peak for 2–3 weeks, compare. Timing matters less than the video. |
| Bio, name field, profile | Read `references/profile.md`. | Name field + 3 bio options + what to pin. Nothing else. |
| Creator Rewards, LIVE, gifts, "how do I make money on TikTok" | Read `references/monetization.md`. | Eligible now / close / missing, one earlier way to earn (brand deals, Shop affiliate), and "confirm in TikTok Studio → Monetization". |
| "Views dropped" with no platform named, or several platforms | If the analytics-review skill is available, use it; otherwise review the numbers as in step 3. | |

Everything else ("I'm stuck", "how do I grow") gets the diagnosis below.

## 2. Inputs

Ask for what's missing, in one message: niche, followers, how long they've posted, posting frequency, goal, and **TikTok Studio → Analytics** for the last 28 days (views, followers gained, traffic sources, and their 3 best and 3 worst videos with length, average watch time, % watched in full, shares). A screenshot works. Without analytics, give the plan as hypotheses and say what to measure.

## 3. Diagnose before advising

Read the numbers in this order, because each depends on the one before:
1. **Retention.** Average watch time far below video length, or a low % watched in full, means the hook or pacing is the problem, not reach.
2. **Shares and saves per 1,000 views.** The strongest signal that a video should travel. Many shares on one topic means making more "send this to someone" content on it.
3. **Traffic sources.** Mostly For You means reach works. A growing Search share means keywords are paying off. High Following with low For You means it reaches fans but not new people.
4. **Profile conversion.** Many views but few follows means the profile and series give no reason to follow.
5. **Niche consistency.** If the best videos are on different topics, follow the topic of the best performers.

Compare against the creator's **typical views** (median of their last 10–15 videos), not their one viral hit. Before advising a format change, check it against their goals: some monetization programs have format rules (see `references/monetization.md`), so don't tell someone chasing Creator Rewards to cut every video short.

## 4. Levers

- **TikTok SEO:** find what the audience searches (search autocomplete, "Others searched for", their own Search terms in Analytics, Creator Search Insights where available). Put the same keyword in the first caption line, the first on-screen text and the spoken words.
- **Rhythm:** a cadence they can keep for 3 months, filmed in batches. Series ("Part 1, 2, 3") give people a reason to follow.
- **One change at a time**, so the creator can tell what worked. Never promise view or follower numbers.

## Output

**Short version** (narrow questions): the answer shape from step 1, in a few lines.

**Full version** (diagnosis and plan):

```
## What's holding you back
[2–4 sentences: the main bottleneck and the numbers that show it]

## This month
Week 1: [one change to test] · measure: ...
Week 2: ...
Week 3: ...
Week 4: compare % watched in full, shares per 1K views, follows per 1K views, Search share

## Keywords to own
[only if search data supports it: keyword · where it came from · video idea]
```

Add profile or monetization sections only if the creator asked or the diagnosis points there. Match the length and specificity of `references/examples.md`.

## Before you send

- Every claim about their account cites a number they gave; nothing is invented.
- Any posting time is labelled a starting point, with how to test it.
- No advice conflicts with their stated goal (format length vs monetization rules).
- Eligibility facts come from `references/monetization.md`, with "confirm in TikTok Studio".
- No view or follower predictions.

## With CreatorsJet (optional)

If brand deals are a goal and the CreatorsJet connector is available, offer to check the TikTok account is linked to their media kit (`CreatorsJet:social_list`) so brands see current numbers.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `video-hooks`: fix weak first seconds
- `short-video-script`: script the videos in the plan
- `tiktok-trends`: adapt trends to the niche
- `tiktok-shop-affiliate`: earn from products
- `analytics-review`: a deeper look across platforms
