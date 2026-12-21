---
name: tiktok-trends
description: "Turns trends into videos for the creator's niche on TikTok, Instagram Reels and YouTube Shorts: a fit test, 3 niche adaptations with beats and on-screen text, and sound rules for sponsored posts. Also shows where to find what's trending. Use when a creator asks what's trending, about trending sounds or audio, whether to jump on a trend, or pastes a trend and asks for ideas. With no platform named, assume TikTok and Reels. For the full script, see short-video-script. For a growth plan, see tiktok-growth."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Trends (TikTok, Reels, Shorts)

A trend helps only when it carries the creator's **own niche message** to new people. Copying an off-niche trend brings views from the wrong audience and confuses the feed about who the account is for. The value here is **adapting** a real, current trend fast and well. Never invent trends, sounds or "what's viral this week".

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## 1. Quick requests

| Request | Answer shape |
|---|---|
| A pasted or described trend ("can I use this?") | The main path below: fit verdict, 3 adaptations, sound note. |
| "What's trending?" / "top trending sounds" | With live web access: name only trends you found, each with source and date. Without it: don't list sounds; give the 4-step check from step 4 and offer to adapt what they find. |
| "Can I use this song in a sponsored post?" | The sound rules in step 3 only. |

## 2. Adapt the trend (main path)

**Fit test**, a quick verdict with reasons:
- **Niche fit** (essential): can it carry the creator's usual topic or point of view?
- **Timing:** is its curve still rising? Formats can work later than sounds.
- **Effort:** can it be filmed today with what they have?
- **Brand safety:** skip mockery, dangerous challenges and sensitive news.

If it fails niche fit, say "skip it" and why. That's a valid answer.

**3 adaptations**, each different:
- **Swap the subject:** same format, the creator's topic.
- **Expert twist:** the format makes a useful point (myth vs fact, a mistake, before/after).
- **Audience POV:** a situation the audience lives.

For each: on-screen text for the first second, 3–5 beats, a caption angle, and the sound (named only if the creator gave it or you verified it).

Tell them to film while the trend is still rising and to check its curve again before posting. Don't give lifespans as facts.

## 3. Sounds and sponsored posts

Read `references/sound-rules.md` when the video is sponsored, for a business account, or will run as an ad. In short: popular songs on personal accounts aren't licensed for brand content; use the platform's commercial library or original audio; turn on the paid-partnership setting; and check the brand contract for music clauses before any Spark Ads or whitelisting.

## 4. Finding trends (secondary)

Give this 10-minute check when they ask what's trending and you can't verify live:
1. **TikTok Creative Center** → Trends: hashtags, songs and videos by country and industry, with a rising or peaking curve.
2. **The feed, with intent:** 10 minutes in the niche; save formats or sounds used by 3+ different creators.
3. **Search bar:** niche keyword, then the suggestions and "Others searched for".
4. **Sound pages:** how many videos use it and whether recent ones still get views.

For Reels, check the Reels audio page (the arrow marks rising audio); for Shorts, the sound's Shorts count.

## Output

**Short version** (one pasted trend):

```
Verdict: [use it / skip it] · why: ...

1. [angle name]
On screen: "..."
Beats: ... → ... → ...
Caption angle: ...

2. ...
3. ...

Sound: [their sound / original audio] · [sponsored note if relevant]
Film first: [#] because ...
```

**Full version** (several trends): repeat the block per trend that passes, then a "Skip" list with one line each. Match the length and specificity of `references/examples.md`.

## Before you send

- No trend or sound is named as current unless the creator gave it or you have a dated source.
- Each adaptation has on-screen text and beats, and fits the creator's niche.
- No trend lifespans or timing figures are stated as facts.
- Sponsored or business content has the music-rights and disclosure notes.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `short-video-script`: script the chosen adaptation
- `video-hooks`: on-screen text for the first second
- `tiktok-growth`: check whether trends bring followers
- `content-calendar`: plan seasonal moments ahead
