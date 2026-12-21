---
name: youtube-script
description: "Writes filmable long-form YouTube scripts: hook options, a structure that keeps viewers watching, a timed script with spoken and B-roll columns, a natural sponsor read and chapters. Use when a creator asks for a YouTube script or outline, talking points, help scripting a video, a better intro, or wants notes, a blog post or a transcript turned into a video script. For Shorts, Reels or TikTok scripts, see short-video-script. For titles and thumbnails, see youtube-title-thumbnail."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# YouTube script

The job is a script the creator can film, where every section earns the next minute. YouTube rewards videos people keep watching, so padded intros, generic advice and hooks the video doesn't pay off are what lose viewers.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Just an outline"** → the promise, 3 hook options, and sections with a time budget each.
- **"Fix my intro"** → what loses viewers in the current one, then 3 rewritten hooks of different types.
- **"Turn this blog post / transcript into a script"** → keep their wording and facts, restructure for watching, and flag anything that needs a visual.

## 1. Brief (ask only what's missing)

- **The one promise:** what the viewer has or knows by the end, in one sentence.
- **Target length** (long-form only; Shorts need a short-form script).
- **Format:** talking head, tutorial, vlog, list, story, review, comparison, explainer.
- **Audience level**, which decides how much to explain.
- **Voice:** a past script or transcript to match their words and rhythm.
- **Title and thumbnail**, if they exist: the first 30 seconds must deliver that promise.

For a quick draft, state your assumptions in one line and write.

## 2. Structure

Read `references/structures.md` and pick the structure that fits the format; say which in one line.

## 3. Write

**Hook (first 15–30 seconds):** confirm the title and thumbnail promise straight away, open a loop (a question, a stake, or the result shown first), and skip greetings, channel intros and sponsor reads. Offer 3 hooks of different types and use the strongest.

**Body:** escalate value, tease the best point early and pay it off late, and mark a pattern break every 30–90 seconds (B-roll, graphic, angle change, quick story). Re-hook at transitions. Fewer, deeper points beat a long list, and the hook's numbers must match the body ("five mistakes" means five sections).

**CTA:** one ask after a payoff; at the end, point to a specific next video.

**Sponsor read:** after the hook and first payoff, never before value. Write it as spoken copy with a clear disclosure ("this video is sponsored by…"), keep the creator's experience as `[placeholders]`, flag product claims that need a source, and remind them to tick YouTube's paid-promotion setting.

**Length:** about 150 spoken words per minute. Count the words in the spoken column; if the script is shorter than the target, say by how much and what to add rather than padding with placeholders. Chapter rules are in `references/youtube-specs.md`.

## Output

**Short version** (outline or intro requests): as in Quick requests.

**Full version:**

```
# [Working title]
Promise: [one sentence] · Target: [x min] · Estimated runtime: [m:ss] · Structure: [name]

## Hook options
1. ...
2. ...
3. ...

## Script
| Time | Spoken | Visual / B-roll / on-screen text |
|---|---|---|
| 0:00 | ... | ... |

## Chapters
0:00 ...

## To check before filming
- [claims to verify, placeholders to fill, disclosure setting]
```

Match the length and specificity of `references/examples.md`.

## Before you send

- The estimated runtime comes from the counted spoken words and is within about 10% of the target, or the shortfall is stated.
- Every number or claim in the hooks is delivered in the script, and unsourced claims ("studies show", "99% accurate") are flagged, not asserted.
- Sponsored videos have a spoken disclosure, a reminder to tick the paid-promotion setting, and placeholders for the creator's real experience.
- Chapters follow the rules in `references/youtube-specs.md`.
- A requested length is met with real spoken copy built from the brief; only lines that need the creator's own experience are placeholders. Counts and lists in the script agree with each other ("eight things" means eight items on screen).

## With CreatorsJet (optional)

When the video features a brand the creator works with, offer to draft the disclosure and sponsor read. With the CreatorsJet connector, offer to add the published video to their media kit portfolio (`CreatorsJet:media_kit_get`, then `CreatorsJet:media_kit_upsert_item`) after they confirm.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `youtube-title-thumbnail`: package the video before filming
- `youtube-seo`: description, chapters and tags for publishing
- `video-repurposing`: turn the finished video into clips and posts
- `video-hooks`: more hook options
