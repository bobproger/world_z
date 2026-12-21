---
name: video-hooks
description: "Writes, scores and fixes video hooks as complete packages (spoken line, on-screen text and first frame) for TikTok, Reels, Shorts and YouTube intros. Use when a creator asks for hooks, viral hooks, a hook generator, a better opening line, why people swipe away in the first seconds, or 'the first 3 seconds of my reel are boring'. For YouTube titles and thumbnails, see youtube-title-thumbnail. For the full script after the hook, see short-video-script or youtube-script."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Video hooks

Viewers decide in about a second from **what they see, read and hear at the same time**, so a strong hook lines up three layers: the first frame, the on-screen text and the spoken line. The most common mistake is a hook that promises something the video doesn't deliver: it gets the view, then the swipe, and the platform shows the video to fewer people.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- "Hooks for my video about X" → the top 3 packages with scores and one line each on why. The full list of 10 only if they ask.
- "Fix this hook" → what's weak, then 3 rewrites (step 4).
- "Why do people swipe away?" → diagnose the first second (step 4), then 3 rewrites.

## 1. Find the payoff first

You can't write a hook without knowing what it pays off. Get what the video delivers (result, tip, reveal, story ending, opinion), the format (short video or long-form YouTube), who it's for, and the style (talking head, voiceover, faceless, text-only). If the creator only has a topic, ask for the single most surprising or useful thing in the video. The best hooks move the most interesting moment of the video to the front.

## 2. Generate

Read `references/hook-types.md`. Draft 10 packages across at least 5 hook types. Each package has a spoken line, on-screen text of 5–8 words (readable in a second), and the first frame (what's on screen at 0:00).

Rules that make hooks work:
- **Start in the middle.** The first word carries meaning: no greeting, no name, no "so today".
- **Specific beats vague**, but only with the creator's own facts. Use their numbers exactly as given; never derive a new figure (a price per plate, a timeframe, a result). If a number would help and they didn't give one, write `[your number]`.
- **One idea**, about 2 seconds to say for short-form. Count the words (about 5 spoken words per 2 seconds).
- **Text and speech reinforce, not repeat.** Many people watch muted, so the text alone must make sense.
- **Visual change by second 1–2**: movement, a cut, or the payoff shown early.
- **Honest.** The video delivers what the hook promises, early. No fake urgency, controversy or results.
- **Long-form YouTube**: the hook is the first 15–30 seconds and confirms the title and thumbnail promise. Write a 3–4 line opening, not one line.

## 3. Score and pick

Score each package 1–5 on four criteria and show all four scores:
- **Stop power**: would it stop a scroll in this niche?
- **Clarity**: does the viewer know what they'll get within 2 seconds?
- **Payoff match**: does the video deliver exactly this?
- **Fit**: does it sound like the creator? (If you don't know their voice, score fit on the brief and don't comment on it.)

Rank strictly by total; the top 3 are the three highest totals. Suggest testing the top 2 on two similar posts, or as trial or alternate versions where the platform offers that.

## 4. Fixing a weak hook

1. Say what's weak, using the four criteria.
2. Describe what the viewer sees and hears in second 1.
3. Give 3 rewrites using different hook types, same payoff.

If they share retention data: a big drop in the first 3 seconds points to the hook or first frame; a drop later means the hook over-promised or the middle drags. Say which.

## Output

Short version (default):

```
Payoff: [one sentence]

1. [Type] · 17/20 (stop 5 · clarity 4 · payoff 4 · fit 4)
   Spoken: "…"
   Text: "…"
   First frame: …
   Why it works: …
2. …
3. …

Test 1 vs 2 on your next two posts.
```

Full version (only when asked for more): the same, plus a table of the other 7 packages with their four scores and totals, sorted by total.

Match the length and specificity of `references/examples.md`.

## Before you send

- Every number, price, result or timeframe in a hook comes from the creator, or is a `[placeholder]`.
- Each score shows all four criteria, totals add up, and the order follows the totals.
- Spoken lines for short-form are about 2 seconds (count the words); on-screen text is 8 words or fewer.
- Each hook's payoff matches what the video actually delivers.
- No rubric labels or internal wording ("stop 1", "full list of 10") in the reply; scores, if shown, are a simple column.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `short-video-script`: build the full script from the chosen hook
- `youtube-script`: long-form intro and structure
- `youtube-title-thumbnail`: the click before the hook
- `analytics-review`: check 3-second hold and retention afterwards
