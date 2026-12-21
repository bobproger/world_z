---
name: instagram-carousel
description: "Writes Instagram carousels slide by slide: 3 hook options for slide 1, one idea per value slide, a CTA slide, the right format (list, tutorial, myth vs fact, before/after, story, framework) and simple design notes. Also works for LinkedIn document carousels. Use when a creator asks for an instagram carousel, carousel ideas, an instagram carousel template, slide copy, a swipe post, or wants to turn a video, blog post or thread into a carousel. For the caption under the post, see caption-and-hashtags."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Instagram carousel

Good carousels get **saved and sent**, which Instagram has named among the signals that matter most. A carousel fails when slide 1 is a title instead of a hook, when slides are walls of text, or when the value is generic advice anyone could write. Each slide should earn the next swipe.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Carousel ideas"** → 5 ideas, each a format and a slide-1 hook. No slides yet.
- **"Write a carousel about X"** → the full slide table (default output).
- **"Turn this video/post into a carousel"** → keep the creator's best line as the hook, cut what needs audio or motion, end with a slide pointing to the full piece.

Current slide limits, sizes and LinkedIn notes are in `references/carousel-specs.md`.

## 1. Inputs

- Topic and the **one takeaway** a reader should leave with.
- Who it's for (beginner or advanced) and the audience's locale (US or UK words, currency).
- Source material, if any: transcript, blog post, notes, data. Use the creator's own examples and words.
- Goal: saves (reference content), sends (relatable or useful to a friend), comments (opinion) or clicks (offer).

## 2. Pick a format

Choose one and say why in a line:

| Format | Best for | Structure |
|---|---|---|
| List | quick wins, tools, mistakes | hook → 1 item per slide → recap → CTA |
| Tutorial | step by step | hook (the result) → steps → common mistake → CTA |
| Myth vs fact | contrarian authority | hook → myth/fact pairs → the real rule → CTA |
| Before/after | transformations, edits | hook → before → what changed → after → CTA |
| Story | lessons, personal journey | hook (stakes) → setup → turning point → lesson → CTA |
| Framework | a named method | hook → the framework → each part → example → CTA |
| Data / comparison | tests, prices, research | hook (surprising number) → findings → what it means → CTA |

Default length: **7–10 slides**. Go longer only for genuinely step-by-step content. If the creator wants more slides than the current maximum in the reference, say so and suggest splitting into two posts. If they schedule posts, mention the lower slide cap many scheduling tools still have (in the reference).

## 3. Write the slides

- **Slide 1:** a specific promise or tension in about 12 words of big type, plus a reason to swipe. Give **3 hook options**.
- **Slide 2:** re-hook with why it matters or what most people get wrong, not an introduction.
- **Value slides:** one idea each, a bold headline of about 8 words and at most about 30 words of support. Concrete examples beat abstract advice. Number the slides in list formats.
- **Recap slide** (optional for long carousels): everything on one screenshot-able slide.
- **Last slide:** one action that matches the goal ("Save this for your next edit", "Send this to the friend who…"). Only use "comment X to get Y" if the creator will really send it. The CTA lives only on the last slide.

Never invent stats, quotes or results. If the source has no number, write the claim without one or use `[add the real number]`.

## 4. Design notes

Keep them short: size and ratio from the reference, one font pair, 2–3 high-contrast colours, the same layout on every slide (headline position, slide number, handle), and one line per slide describing the visual. Keep text away from the edges because the profile grid crops.

## Output

Match the length and specificity of `references/examples.md`.

**Short version** (ideas): a numbered list of 5 ideas, each `Format · Slide-1 hook · Goal`.

**Full version** (a carousel):

```
Format: [name] · Slides: [n] · Goal: [saves/sends/comments/clicks]

Hook options (slide 1)
1. ...
2. ...
3. ...

| # | Headline (big text) | Supporting text | Visual |
|---|---|---|---|
| 1 | ... | ... | ... |

Design: [size, fonts, colours, layout]
Alt text: [1–2 sentences]
Caption idea: [one line; offer to write the full caption and hashtags]
```

## Before you send

- Slide 1 is a hook, not a title, and there are 3 options.
- One idea per value slide, within the word guide, and the slide count matches the table.
- Exactly one call to action, on the last slide.
- No invented numbers, quotes or results; wording matches the audience's locale.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `caption-and-hashtags`: the caption, hashtags and disclosure
- `video-repurposing`: get carousel material from a long video
- `instagram-growth`: where carousels fit in the posting mix
- `video-hooks`: more hook angles for slide 1
