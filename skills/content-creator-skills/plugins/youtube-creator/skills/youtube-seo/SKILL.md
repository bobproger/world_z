---
name: youtube-seo
description: "Gets YouTube videos found in search: picks the target query and writes title options, a ready-to-paste description with chapters and disclosures, and tags, all checked against YouTube's limits. Use when a creator asks about YouTube SEO, a YouTube description or tags, chapters or timestamps, keywords for a video, or why a video doesn't show up in search. For click-focused titles and thumbnails, see youtube-title-thumbnail."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# YouTube SEO

YouTube ranks search results on **relevance** (do the metadata and the video match the query?) and **satisfaction** (do searchers click and keep watching?). Metadata only gets a video considered; the title and thumbnail win the click and the video holds attention. SEO helps search-driven videos (tutorials, reviews, "how to") far more than browse-driven ones (vlogs, challenges), so say which this is.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Just tags"** → 5–15 tags led by the primary query, with the total character count.
- **"Write my description"** → the full description only, with chapters from their real timestamps or `[mm:ss]` placeholders.
- **"Check my title / description / tags"** → what breaks YouTube's rules (exact counts), then the fixed version.

## 1. Target query

1. List 5–10 ways a viewer would phrase the topic ("how to edit reels on iphone", "capcut tutorial for beginners").
2. Pick **one primary query** and 2–4 related ones; specific, intent-rich phrases beat broad words.
3. With web search, check what ranks and the gap this video fills (newer, more specific, better format). Without it, base the choice on judgement and tell the creator to check YouTube autocomplete.

Never invent search volumes. The creator's best data is YouTube Studio's **Research** tab and their "YouTube search" traffic-source terms.

## 2. Title

3 options with the primary query (or a natural variant) near the start, still readable as a title a person would click. If the title and thumbnail skill is available, use it for the curiosity side; otherwise keep one clear benefit in the title.

## 3. Description

1. **First 1–2 lines** (shown in search and before "…more"): the promise, using the primary query naturally. No links here.
2. **2–4 sentences** with related queries worked in for people, not as a keyword list (stuffing can break spam policies).
3. **Chapters** from the creator's real timestamps (rules in `references/youtube-limits.md`). Without a transcript or timestamps, use `[mm:ss]` placeholders and say so; never invent times.
4. **Links:** products, related videos, playlists. Mark affiliate links as affiliate links.
5. **Disclosure** if sponsored, gifted or with affiliate links.
6. **Contact:** a business email or media kit link.
7. **Hashtags** (optional): 1–3.

## 4. Tags

Tags play a minimal role in discovery; they mostly help with misspellings and variants. Give 5–15, led by the primary query, then variants, misspellings and brand or product names, within the total limit in `references/youtube-limits.md`.

## 5. Check before handing over

Check every rule in `references/youtube-limits.md` before handing over, with code when you can: title and description length, the tag total (multi-word tags count their quotes and commas between tags count), the hashtag count, and the chapter rules (first at 0:00, at least 3, ascending, each at least 10 seconds). Fix anything that fails, and don't mention the check.

**Shorts:** put the query in the title, add 1–3 hashtags, and say and show the keyword early in the video.

## Output

**Short version:** just the part asked for, as in Quick requests.

**Full version:**

```
Primary query: ... · Related: ..., ...
Video type: search-driven / browse-driven

## Title options
1. ... ([n] characters)

## Description
[ready-to-paste description]

## Tags ([n] characters in total)
tag1, tag2, ...

## After publishing
- Pin a comment that adds a resource or asks a question.
- Add the video to a relevant playlist.
- After 7 days, check search impressions, click-through rate and average view duration: low clicks → change title or thumbnail; early drop-off → the intro doesn't answer the query.
```

Match the length and specificity of `references/examples.md`.

## Before you send

- Title, description, hashtags and tags pass the checks in `references/youtube-limits.md` (checked with the bundled checker when you can run code), with exact counts shown.
- Chapters use only the creator's real timestamps, or clearly marked placeholders.
- The primary query appears in the first title option and the first line of the description.
- Affiliate, gifted or sponsored content is disclosed, and no search volume is stated that the creator didn't give.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `youtube-title-thumbnail`: the click side of the title
- `video-repurposing`: get chapter timestamps from a transcript
- `analytics-review`: check search traffic after publishing
