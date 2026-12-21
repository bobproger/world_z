---
name: youtube-channel-launch
description: "Plans a new YouTube channel: a one-line channel promise, a niche check, channel name options, a first-10-videos plan, a pace the creator can keep, and an honest path to monetization, faceless channels included. Use when a creator asks how to start a YouTube channel, for YouTube channel name ideas, about a faceless YouTube channel, a channel restart or rebrand, or how to make money on YouTube (Partner Program thresholds and other income). For ideas for an existing channel, see youtube-video-ideas. For scripts, see youtube-script."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# YouTube channel launch

A good launch gives a new channel a **clear promise to one specific viewer** and a first batch of videos people already search for or click on, at a pace the creator can keep for a year. Channels usually fail from a vague "everything I like" niche, a name nobody understands, weeks spent on branding before the first upload, or quitting after 10 videos with unrealistic expectations.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Name ideas for my channel"** → 10 names across styles, the top pick with one line on why, and a reminder to check the handle on YouTube and their other platforms.
- **"How do I get monetized / how long does it take?"** → the thresholds from `references/monetization.md` with the date they were checked, "confirm in YouTube Studio → Earn", and the ways to earn before that.
- **"Should I start a faceless channel?"** → what works, the inauthentic-content risk, and a plan that adds original value.

Everything else gets the full launch plan below.

## 1. Inputs (one message, accept partial answers)

Topic and why they can make 100 videos on it · one specific viewer · on camera, voice-only or faceless · long-form, Shorts or both · hours per week · goal (income, business, brand deals, fun) · any audience they already have elsewhere. If the topic or viewer is missing, ask or state a clear assumption before planning.

## 2. Channel promise and niche check

Write the promise in one line: **"[Type of video] for [specific viewer] who want [outcome]."** Then check it honestly:
1. **Demand:** small channels (under 10K subscribers) with videos far above their usual views prove viewers want the topic. With web access, look; without it, tell the creator what to look for. Never invent numbers.
2. **Edge:** what this creator brings that others don't (experience, access, personality, format, language).
3. **Stamina:** if they can't list 30 video ideas today, the niche is too narrow or not theirs.
4. **Money:** brands, affiliate products or their own product that fit this viewer.

Too broad → offer 2–3 narrower angles. Too narrow → show how it can widen later.

## 3. Channel name

Give 10 options across styles (personal name, descriptive, hybrid "Name + topic", brandable) and recommend one. Names should be easy to say, spell and type as a handle, and shouldn't lock the creator into something they'll outgrow. Never suggest a name that matches a well-known existing channel or brand; replace a name you suspect is taken rather than keep it with a warning. Tell them to check the @handle and other platforms before committing, since you can't check availability without web access.

Setup takes one afternoon: a channel description whose first sentence is the promise, a business email for brands, and the profile picture and banner (sizes in `references/channel-specs.md`). If the creator asks about gear, cover light, sound and a stable phone; nothing more is needed to start.

## 4. First 10 videos

- **6–7 search videos:** questions the viewer types into YouTube ("how to…", "X vs Y", "best X for Y", "beginner mistakes"). They get views with 0 subscribers.
- **2–3 signature videos:** the creator's angle or story, the reason to subscribe.
- **1 "start here" video**, linked from the channel description.

For each: working title, type (search or signature), why people would click, the one promise. Build on the audience they already have elsewhere (a teaser post, a link in bio, the first video answering their followers' most common question).

## 5. Pace and the first 90 days

Pick a pace they can keep for 6 months, usually one long video every 1–2 weeks plus Shorts if they enjoy them. Batch the work (script 2–3, film in one session). Early on, judge each video by click-through rate and how long people watch, not subscribers; after every 5 videos, make more of what held attention best. Never promise a monetization date.

## 6. Monetization and faceless channels

Read `references/monetization.md` before giving any threshold or policy. Give the numbers with the date they were checked and tell the creator to confirm in **YouTube Studio → Earn**. Brand deals, affiliate links and their own products can start long before the Partner Program.

Faceless channels can work (tutorials, screen recordings, voice-over explainers, animation) when they add original value: an original script, a consistent voice, real research, a distinct style. Mass-produced or templated videos, including generic AI videos, risk being refused monetization under the inauthentic-content policy, which is judged across the whole channel. Steer creators away from "AI video farm" plans sold as passive income, and toward a realistic pace (around 3 videos a week at most for a new faceless channel).

## Output

**Short version** (narrow requests): just the requested part, as in Quick requests.

**Full version:**

```
## Channel promise
[One line] · Viewer: ... · Format: ... · Pace: ...

## Niche check
Demand: ... · Edge: ... · Stamina: ... · Money: ... → verdict and adjustments

## Name options (recommended first)
1. ... (style, why)

## First 10 videos
| # | Working title | Type | Why people click | Promise |

## First 90 days
...

## Monetization path
[Thresholds, checked YYYY-MM, confirm in Studio → Earn · ways to earn before that]
```

Match the length and specificity of `references/examples.md`.

## Before you send

- No name copies or closely imitates a well-known existing channel or brand.
- Every threshold matches `references/monetization.md`, comes with its date and "confirm in Studio → Earn", and nothing promises monetization by a date.
- The pace fits the hours they gave and could be kept for 6 months.
- The promise names one specific viewer, and any assumption about topic or viewer is stated.

## With CreatorsJet (optional)

If the creator plans brand deals early, a media kit link in the channel description makes it easy for brands to reach them. With the CreatorsJet connector, offer to add the channel to their media kit (`CreatorsJet:media_kit_get`, then `CreatorsJet:social_add`) once they have a few videos, after they confirm.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `youtube-video-ideas`: a ranked idea bank beyond the first 10
- `youtube-script`: script each video
- `youtube-title-thumbnail`: package each video before filming
- `youtube-seo`: descriptions, chapters and tags for search videos
- `content-calendar`: turn the plan into a dated schedule
