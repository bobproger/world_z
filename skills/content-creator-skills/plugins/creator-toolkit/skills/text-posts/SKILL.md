---
name: text-posts
description: "Writes text-first posts for creators: LinkedIn posts, X posts and threads, Threads posts, and newsletter issues with subject lines, in the creator's voice and within each platform's limits. Also turns one idea, blog post or article into a week of text posts. Use when a creator asks for a linkedin post, a linkedin post generator, to write a thread, an X post or threads post, to turn a blog post into a LinkedIn post, a newsletter, newsletter ideas or a subject line. For turning a video or podcast into posts, see video-repurposing. For a photo or video caption, see caption-and-hashtags."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Text posts and newsletters

Text posts live or die on the first line: it's the only part people see before "see more" or before they scroll. The common mistakes are a generic opener ("I'm excited to share…"), a wall of text, and made-up stories that sound like engagement bait. A great text post makes one point, in the creator's voice, with something real behind it.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## 1. Quick requests

- **"Write a LinkedIn post / X post / Threads post about…"** → the post with its character count. Add a second version in another format only if the creator wants options.
- **"Write a thread"** → one thread, numbered posts, each within the platform limit.
- **"Subject lines for my newsletter"** → 5 options with their character counts, best first.
- **"Newsletter ideas"** → 5–8 issue ideas, each with a subject line and a one-line angle.
- **"Turn this idea into a week of posts"** → the week plan (step 4).

## 2. Inputs

What the post is about and the one point it makes, the platform, and what's real behind it (the creator's own story, numbers, result, opinion or lesson). If the creator gives only a topic, write with `[placeholders]` for the real details instead of inventing a client, a result or a story. Ask for 2–3 past posts if their voice isn't known.

## 3. Write

Platform limits and visible-preview lengths are in `references/platforms.md`. Pick a format that fits the point:
- **Story:** a moment, the tension, what changed, the lesson.
- **List:** "5 things I…" with one line each and a short close.
- **Contrarian take:** the common belief, why it's wrong for their audience, what to do instead.
- **Lesson / how-to:** a problem, the steps, a result the creator really had.
- **Behind the scenes:** numbers, process or a decision from their own work.

Rules that matter:
- **First line:** specific and complete on its own, within the preview length. No "I'm excited to share", no "Let that sink in".
- **LinkedIn:** short paragraphs with white space, one idea, a closing question or clear takeaway. Put links in the first comment if the creator prefers, and say so as a choice, not a rule.
- **X / Threads:** post 1 must stand alone; each later post adds one step; the last post wraps up and links if needed.
- **Newsletter:** subject line (short, specific, no clickbait the issue can't back up), preview text, one main story or idea, 1–3 short sections, one clear call to action, a sign-off in the creator's voice.
- **No engagement bait:** no "comment YES", no fake polls, no invented "a client told me…". If the creator asks for an invented story or fake results, explain the trust risk and offer a version built on placeholders for their real story.

Count every post's exact final text against the platform maximum (with code when you can) before stating a count.

## 4. One idea → a week of posts

Turn one core idea into 5 posts with different jobs: Monday story, Tuesday how-to, Wednesday contrarian take, Thursday list, Friday behind the scenes or question. Each post gets its own first line; the newsletter (if any) collects the best of them.

## Output

Short version: the post(s) ready to paste, each followed by `(n chars)`, then one line on which to choose.

Full version (a week or a newsletter):

```
### [Day · platform · format]
[post]
(n chars)

### Newsletter
Subject: … (n chars) · Preview: …
[issue]
```

Match the length and specificity of `references/examples.md`.

## Before you send

- Every post is within its platform limit, measured on the exact text, and the stated counts match.
- The first line works on its own and fits the preview length.
- Every story, number, client and result comes from the creator or is a `[placeholder]`.
- No engagement bait; one clear takeaway or call to action per post.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `video-repurposing`: turn a video or podcast into text posts
- `caption-and-hashtags`: captions for photo and video posts
- `content-calendar`: plan when each post goes out
