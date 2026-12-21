---
name: short-video-script
description: "Writes ready-to-film scripts for short vertical videos on TikTok, Reels, Shorts, LinkedIn and Facebook: second-by-second beats, spoken lines, on-screen text, a shot list, and talking-head, voiceover, faceless or sponsored versions. Use when a creator asks for a tiktok script, reel script, shorts script, a faceless video script, 'make this video idea into a script', or a sponsored short video. For long YouTube videos, see youtube-script. For TikTok Shop product videos, see tiktok-shop-affiliate. For hooks only, see video-hooks. For Shorts ideas, see youtube-video-ideas."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Short video script

Short-form video is judged second by second, so a good script has **no setup, one idea, a visual change every few seconds, and a payoff**. The usual failures are a slow intro, three tips crammed into one video, and scripts written to be read rather than filmed.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- "Script for a video about X" → the short version: 1 hook (plus 2 alternatives in one line each), the timed script table and a grouped shot list.
- "Turn this idea / these notes into a reel" → same, keeping the creator's own words where they're good.
- "Sponsored version" → the script with the disclosure beats from step 4.

## 1. Brief (ask only what's missing)

- **The one idea** and its payoff. If there are several, split them into a series.
- **Platform** and target length. Default 20–45 seconds unless the content needs more; limits are in `references/platform-specs.md`.
- **Format**: talking head, voiceover over B-roll, faceless (hands, screen recording, text on footage), skit/POV or green screen. For faceless or voiceover, ask what footage they already have or can film.
- **Sponsored, gifted or affiliate?** If a brand is mentioned and you don't know, ask.

## 2. Structure

| Beat | Time | Job |
|---|---|---|
| Hook | 0–2s | Spoken line + on-screen text + first frame together |
| Context | 2–5s | Why it matters to the viewer (one line, or skip) |
| Value | 5–35s | The tip, steps, story or reveal, with a visual change every 2–4s |
| Payoff | last 3–8s | The result, twist or punchline |
| CTA or loop | last 1–3s | One ask, or a line that runs straight back into the first frame |

For the hook: if the video-hooks skill is available, use it; otherwise write 3 options and pick the strongest.

Format rules:
- **Voiceover / faceless**: visuals must tell the story without sound; write a shot for every line.
- **Skit / POV**: label characters, 2–3 exchanges, punchline in the last 2 seconds.
- **Loop ending**: end on a line that leads into the first frame so replays feel natural.

## 3. Write it

- Spoken lines are short and conversational. Base the stated runtime on the real spoken word count of the lines you actually wrote (about 2.5 words per second), never on a guess.
- On-screen text: 5–8 words per card, inside the safe zone (see the reference).
- Shot list grouped by setup, so everything can be filmed in one session.
- Put the main search keyword in the spoken words, the on-screen text and the caption idea: TikTok and Instagram search read all three.

## 4. Sponsored version

- Say the disclosure early and show it on screen ("#ad", "Paid partnership with …"), and remind the creator to turn on the platform's paid-partnership setting.
- Show the product in use inside the value section, not tacked on at the end.
- Rewrite the brand's talking points in the creator's voice.
- The creator's experience or results go in as `[your real experience]`; never write an endorsement they didn't give. No health, money or before/after claims they can't stand behind. This is general guidance, not legal advice.

## Output

Short version (default):

```
[Working title] · [Platform] · ~[n]s ([n] spoken words) · [Format]
Hook: "…"   (alternatives: "…" / "…")

| Time | Spoken / VO | On-screen text | Shot / B-roll |
|---|---|---|---|
| 0:00–0:02 | … | … | … |

Shot list (by setup)
1. [setup]: shots …
Caption idea: …
```

Full version (when asked for more): add 2 alternate angles for A/B testing and 2–3 follow-up ideas that make it a series.

Match the length and specificity of `references/examples.md`.

## Before you send

- The runtime and word count match a real count of the spoken lines.
- There's one idea, and a visual change at least every 4 seconds in the table.
- Sponsored scripts contain no invented experience or result, and show the disclosure both spoken and on screen.
- On-screen text cards are 8 words or fewer and make sense with the sound off.
- The stated runtime comes from the spoken words actually in the script; if placeholders will add words, say the runtime depends on what they add. The hook is the first spoken or on-screen line of the script.

## With CreatorsJet (optional)

If the video is a brand deliverable and the CreatorsJet connector is available, offer to add the posted video to the creator's media kit portfolio afterwards (`CreatorsJet:media_kit_get`, then `CreatorsJet:media_kit_upsert_item`, after confirming).

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `video-hooks`: more and stronger hooks
- `caption-and-hashtags`: the caption and hashtags for the post
- `video-repurposing`: cut shorts from a long video instead of writing new ones
- `tiktok-shop-affiliate`: product videos that sell through TikTok Shop
