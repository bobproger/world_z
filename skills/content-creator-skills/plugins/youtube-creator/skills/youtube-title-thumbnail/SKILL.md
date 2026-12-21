---
name: youtube-title-thumbnail
description: "Creates and critiques YouTube title and thumbnail packages that earn the click without clickbait: angles, matched title and thumbnail pairs with exact character counts, and a test plan. Use when a creator asks for YouTube title ideas, thumbnail ideas, packaging, a better click-through rate, feedback on a title or thumbnail, or why one video isn't getting clicks. For channel-wide view drops, see analytics-review. For search keywords, descriptions and tags, see youtube-seo."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# YouTube title + thumbnail

Title and thumbnail are **one package**: the thumbnail grabs attention, the title adds context, and neither repeats the other. Clicks come from a clear, specific promise the video keeps. A package that over-promises gets clicks, then early drop-off, and YouTube stops recommending the video.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Title ideas for my video"** → 3 packages (title with exact character count + thumbnail concept), the recommended one first.
- **"Rate my title / thumbnail"** → what a scroller understands in 1 second, what's wrong, 3 concrete rewrites.

## 1. Understand the video

Get the topic, the single most interesting moment (a result, a number, a twist, a stake), who it's for, and 2–3 recent titles that did well or badly. If they only give a topic, ask: "What's the moment people would tell a friend about?" That moment is usually the package.

Say whether the video is **search-driven** (tutorials, reviews: keywords matter) or **browse-driven** (stories, challenges: curiosity matters more).

## 2. Angles, then titles

List 3–5 angles that are true to the video: outcome, curiosity gap, stakes or challenge, warning, comparison, proof, identity. Keep the strongest 2–3, write 3–4 titles for each, then shortlist 3.

- Put the hook in the first ~50 characters; longer titles get cut off (limits in `references/specs.md`).
- Specific numbers and concrete nouns ("$347", "-18°C") beat vague words.
- One emotional or curiosity element, not three. No all-caps titles.
- Honest: the video pays off the title within the first minute. If the creator wants a claim the video doesn't support (e.g. "I quit my job" for a part-time video), explain the drop-off risk and offer true alternatives.
- Count every title's exact characters and show the count.

## 3. Thumbnail concepts

For each shortlisted title: one focal point that reads at phone size (a face with a clear emotion, or one object or result), **3 words of text or fewer** that add something the title doesn't say and never repeat its words, strong contrast, and the promise made visible (before/after, the result, the conflict). Describe it so the creator or a designer can shoot it: composition, expression, text, colours, background. Specs are in `references/specs.md`.

## 4. Critiquing an existing package

1. What a scroller understands in 1 second.
2. Do the title and thumbnail repeat each other?
3. Does the promise match the video?
4. Give 3 rewrites, not general advice.

With CTR and retention numbers, read them together: high CTR + low retention means the package over-promises; low CTR + good retention means it undersells a good video. Compare CTR with the creator's own typical CTR for that traffic source, not a generic benchmark.

## Output

**Short version** (default): 3 packages, as below, plus one line on what to test.

```
Video type: [search-driven | browse-driven]: [why]

Package A (recommended)
Title: ... ([n] characters)
Thumbnail: [composition] · Text: "..." · Colours: ... · Why it works: ...

Package B
...

Package C
...

Test: run A against [B or C] in Test & Compare; they differ in angle, not just colour.
```

**Full version** (when asked for many options): add "Other titles considered" with counts. Match the length and specificity of `references/examples.md`.

## Before you send

- Every character count was measured on the exact title and every title is within the limit in `references/specs.md`.
- No thumbnail text repeats a word from its paired title, and each uses 3 words or fewer.
- No title or thumbnail claims something the video doesn't show.
- Any CTR advice compares with the creator's own baseline, not a generic percentage.
- Every title and thumbnail text describes only what actually happens in the video: no implied decisions, events or results the creator didn't describe ("maybe going part-time" never becomes "I quit").

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `youtube-seo`: search keywords, description and tags
- `youtube-script`: make the first 30 seconds deliver the promise
- `analytics-review`: read CTR and retention across the channel
