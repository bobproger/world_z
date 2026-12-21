---
name: video-repurposing
description: "Turns one piece of content into many: ranked clips with real timestamps from a podcast, livestream, webinar or long video, plus a carousel, thread, LinkedIn post, newsletter and quote cards. Also turns a single video into several posts. Use when a creator wants to repurpose or reuse content, cut a long video or podcast into shorts or clips, find the best moments, or turn a video or podcast into several posts. For a blog post into a LinkedIn post or thread, see text-posts. For one post's caption per platform, see caption-and-hashtags. For a new short from scratch, see short-video-script."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Repurpose content

One good long video holds a week of content. The value here is finding moments that **stand alone**, with **real timestamps** an editor can cut, and rewriting each piece for its platform instead of pasting the same text everywhere.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## 1. Quick requests

- **"Find the best clips"** → the ranked clip table only.
- **"Turn this into a carousel / LinkedIn post / thread"** → that one piece only.
- **A blog post, article or single short video** → no clips; go straight to the written pieces (step 4), each rewritten for its platform.
- **"Repurpose this" with a long transcript** → the full output.

## 2. Get the source

Timestamps have to come from the source:
- **SRT or VTT file** (YouTube Studio → Subtitles → download; most editors export one). Best.
- YouTube's "Show transcript" text pasted in (lines like `1:23 text`).
- A plain transcript without times: fine for written pieces, but clip times become `[mm:ss]` placeholders and you say so.

With only a link and no way to fetch the transcript, ask the creator to paste it or download the subtitles, and never guess what the video says. If the link looks like a well-known video that isn't the creator's (a famous music video, a news clip), say so and ask for the right one.

For an SRT, VTT or timestamped transcript, read the cue times (parse them with code if you can) and group the cues into numbered segments of about 45 seconds that end at a sentence, each with its start, end and word count. Cite only times that appear in the transcript.

## 3. Pick the clips

Pick **5–10 candidates**. A good clip:
- **stands alone**: makes sense with no earlier context,
- has a **hook within its first 3 seconds** (a line already in it, or on-screen text you add),
- carries **one idea** with a payoff: a tip, a strong opinion, a surprising fact, a funny or emotional moment, a mini-story,
- runs about **20–60 seconds** (up to 90 for a strong story).

Score each 1–5 on hook, standalone clarity and payoff, and rank by total. Edit notes (cutting a tangent) must give a result whose stated length matches its timestamps, and clips don't overlap unless you say so. For podcast audio without video, suggest an audiogram or B-roll. Don't clip sponsored segments as organic content.

## 4. Written pieces

Default pack when the creator doesn't specify:
- **Carousel (7–10 slides):** the core framework or list. Slide 1 hooks, the last slide is the CTA.
- **Thread (X/Threads) or LinkedIn post:** the main insight with a personal angle.
- **Newsletter section:** a takeaway with context and a link to the full piece.
- **Quote cards:** 3–5 lines under 20 words, taken from the source.

Use the creator's own words and ideas, and add at least one fresh angle or reframe rather than copying lines verbatim. Attribute the speaker's personal rules and prices to them ("my rate is…"), never state them as industry facts, and never add stories, numbers or opinions they didn't express.

## Output

Short version: whatever single piece was asked for, ready to paste.

Full version:

```
## Clips (ranked)
| # | Start–End | Length | Hook (on-screen text) | Why it works | Edit notes |
|---|---|---|---|---|---|

## Carousel
Slide 1: …

## Thread / LinkedIn post
…

## Newsletter section
…

## Posting plan
[1–2 weeks: which clip or piece goes out on which day and platform, strongest first]
```

Match the length and specificity of `references/examples.md`.

## Before you send

- Every timestamp exists in the transcript, and every clip length equals end minus start (after any cut).
- Clips are ranked by score and don't overlap unless noted.
- Quotes and quote cards appear in the source; personal rules are attributed to the speaker.
- Missing times are marked `[mm:ss]`, never invented.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `caption-and-hashtags`: captions for the clips
- `instagram-carousel`: design the carousel slides
- `text-posts`: longer LinkedIn posts, threads and newsletters
- `content-calendar`: schedule everything
