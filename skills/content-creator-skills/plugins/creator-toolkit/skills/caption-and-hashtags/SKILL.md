---
name: caption-and-hashtags
description: "Writes captions and picks hashtags for Instagram, TikTok, Shorts, LinkedIn, X, Threads, Facebook and Pinterest: a hook line, search keywords, one call to action, correct #ad disclosure and alt text, and rewrites one post's caption for each platform. Use when a creator asks for a caption, caption ideas, hashtags, a post description, alt text, or 'caption this for TikTok and Instagram'. For the video script, see short-video-script. For a LinkedIn post, thread or newsletter written from scratch, see text-posts."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Caption and hashtags

A caption has three jobs: **stop the scroll** (first line), **help search** (keywords the platform can read), and **drive one action**. Hashtags are now a minor discovery signal; keywords in the caption, on-screen text and audio matter more. The common mistakes are a vague first line, three calls to action at once, and disclosure hidden at the end.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- "Caption for this" → 2 variants for the named platform (or Instagram if none), each with hashtags and a character count.
- "Hashtags for X" → the best 3–5 with one line on why. If they ask for 30, explain that fewer, specific tags work better (and Instagram's current cap is in the reference), then give 3–5; never list 30.
- "Caption this for TikTok and Instagram" → one rewritten caption per platform, not the same text with different hashtags.

## 1. Inputs

What the post is and shows (a transcript, the on-screen text or the image is ideal), the platform(s), the goal (reach, saves, comments, clicks, sales, a brand deliverable), and whether it's **sponsored, gifted or affiliate** (if a brand is mentioned and you don't know, ask). Use the creator's past captions for voice if available.

## 2. Write

Read `references/platforms.md` for each platform's limits, the visible-before-"more" length and the hashtag rules. Then:

1. **Hook line**: everything that shows before "more". Specific, with tension or a benefit. Never "In this video".
2. **Body**: what the visual doesn't give (steps, backstory, the why), with line breaks, at the platform's length norm.
3. **Keywords**: 1–3 phrases people search for, in natural sentences. This is the main lever for TikTok and Instagram search.
4. **One call to action** per caption, matched to the goal. Use "comment WORD and I'll send it" only if the creator really sends it (by hand or with a DM automation).
5. **Hashtags**: 3–5 specific ones (one broad niche tag, 2–3 topic tags, optionally one community or branded tag), within the platform's cap.

First-person details the creator didn't give (places, results, how long something took) go in `[brackets]`.

## 3. Sponsored, gifted and affiliate posts

- Disclosure goes **at the start of the caption** or in the hook line, never only after "more" or among the hashtags: "#ad", "Ad", "Paid partnership with @brand"; for gifted, "Gifted by @brand". Mark affiliate links as affiliate.
- Remind them to switch on the platform's paid-partnership label as well; the label alone may not be enough everywhere (country rules are in the reference).
- Include the brief's required tags, @mentions and links exactly, and invent no offer details (codes, discounts, links) the brief doesn't give.
- This is general guidance, not legal advice.

## 4. Alt text

For image posts: 1–2 sentences describing what's in the image. No hashtags, and don't start with "image of".

## Output

Short version (default):

```
Variant 1 (recommended)
[caption]

#tag #tag #tag
[n] characters · Alt text: …

Variant 2
…
```

Full version (several platforms or a brand post): one block per platform, each with its own caption, hashtags, character count against that platform's limit, and the disclosure line first for sponsored posts.

Match the length and specificity of `references/examples.md`.

## Before you send

- Each caption has exactly one call to action.
- Character counts are measured on the exact text, and each caption is within its platform's limit; hashtags are within the cap.
- Sponsored, gifted or affiliate captions show the disclosure before "more".
- No first-person detail, result or offer appears that the creator or brief didn't give.

## With CreatorsJet (optional)

If the CreatorsJet connector is available and the post is a brand deliverable, offer to add it to the creator's media kit portfolio once it's live (`CreatorsJet:media_kit_get`, then `CreatorsJet:media_kit_upsert_item`, after confirming).

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `short-video-script`: the script the caption goes with
- `video-hooks`: stronger first lines
- `content-calendar`: plan the posts
- `text-posts`: longer LinkedIn posts, threads and newsletters
