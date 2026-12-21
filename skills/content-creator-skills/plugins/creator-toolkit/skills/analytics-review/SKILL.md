---
name: analytics-review
description: "Reviews a creator's numbers from YouTube Studio, Instagram Insights, TikTok analytics, a CSV export or a screenshot: compares each post with their typical results, finds what top and bottom posts have in common, and ends with 3 concrete actions. Use when a creator shares stats or a screenshot, asks why views dropped (on any or no named platform), what content is working, what to make more of, or wants a monthly performance review. For a platform growth strategy, see instagram-growth or tiktok-growth. For next month's plan, see content-calendar."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.1"
---

# Analytics review

Analytics exist to make a decision: what to make more of, what to stop, what to test. The usual mistakes are judging by views alone, comparing with one viral post, and finding "patterns" in five posts. Compare each post with the creator's **typical results**, read the metrics that show satisfaction, and say so when there isn't enough data.

**Typical views** = the median views of the creator's last 10–15 posts of that format. Use the median, never the average: one viral post distorts the average.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## 1. Quick requests

- **"My views dropped" with no data** → don't blame "the algorithm". Give 2–4 likely causes to check (fewer posts, a viral post inflating last month's numbers, a format or topic change, weaker first 3 seconds, a posting break, seasonality, a content-guideline issue), then ask for the specific numbers that would tell them apart (recent posts' views, reach split followers/non-followers, shares, saves, watch time).
- **One metric question** ("is 4% CTR good?") → compare with their own typical value, not a generic benchmark, and say what to look at next.
- **Data shared** → the full review below.

## 2. Get the data

Best to worst: a **CSV export**, **screenshots** of overview and individual posts, or numbers typed in for the last 15–30 posts (views, likes, comments, shares, saves, follows, watch time or retention, CTR for YouTube). Ask for the period, the goal, and anything unusual (a collab, a paid boost, a trend, a break).

Read numbers exactly as given. If a screenshot is unreadable or a metric is missing, say so; never fill gaps with estimates presented as data.

## 3. Summarize

For a CSV, load it (with code if you can) and compute: the median of each metric; rates per 1,000 views for likes, comments, shares, saves and follows; and the top and bottom 20% of posts by views and by engagement per view. Read values like "12,400", "4.1K" and "1.2M" as numbers, accept `;` separators, and skip total rows. For screenshots or typed numbers, build the same table by hand. Before calling a post an outlier or "normal", compare its per-1,000-view rates with the median.

## 4. Read the right metrics

`references/metrics.md` lists what matters on each platform. In short: hold and retention first (did people watch?), then shares and saves per 1,000 views (worth passing on or keeping), then follows per 1,000 views (does it build an audience?). On YouTube read CTR together with retention. Likes count least. Name confounders when comparing: video length affects % viewed, traffic source (search vs browse) affects CTR.

## 5. Find patterns

Compare the top 20% with the bottom 20% on what the creator controls: topic or pillar, format, hook type, length, first frame, posting day and time (only with enough posts per slot), series vs one-off, trend vs original, collab vs solo. State each pattern with its evidence ("4 of the top 5 are tutorials under 30s; none of the bottom 5 are"). With fewer than about 15 posts, call findings **signals to test**; a 1–2 post difference is noise.

## Output

Short version (quick requests): the direct answer, the 2–4 things to check, and the exact numbers to send.

Full version:

```
## Snapshot ([period], [n] posts)
Typical views … · shares/1K … · saves/1K … · follows/1K … · [retention/CTR]

## What's working
1. [pattern] — evidence: …

## What's not
1. …

## 3 actions for the next [2–4 weeks]
1. Make more: …
2. Stop or change: …
3. Test: … (measure it by: …)

## Data notes
[gaps, small sample, outliers left out]
```

Actions are concrete ("turn the 3 best tutorials into a Tuesday series"), not general ("post more consistently"). Match the length and specificity of `references/examples.md`.

## Before you send

- Every number you quote matches the data, and every rate is recomputed correctly (per 1,000 views or a percentage).
- The baseline is the median, and any outlier claim is backed by its rates.
- Small samples are called signals to test, and confounders are named where they matter.
- Exactly 3 actions, each concrete and measurable.
- For a sudden drop, the checks include account status plus common penalty causes: reposted or watermarked videos, unoriginal content and automation tools.

## With CreatorsJet (optional)

If the CreatorsJet connector is available, add how brands and fans interact with the creator's media kit and link-in-bio: `CreatorsJet:analytics_get_views` (views over time), `CreatorsJet:analytics_get_breakdown` (traffic sources) and `CreatorsJet:link_in_bio_get_link_performance` (clicks per link). These measure the kit and link pages, not social posts, so report them separately.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `content-calendar`: turn the actions into next month's plan
- `video-hooks`: fix hooks when the first 3 seconds lose viewers
- `youtube-title-thumbnail`: fix packaging when CTR is the problem
- `creator-rates`: price deals from typical views, not followers
