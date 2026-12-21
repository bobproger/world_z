---
name: media-kit
description: "Writes the content and layout of a one-page creator media kit that brands read: pitch line, bio, audience, dated numbers per platform, best content, past brands with results, services and contact, or reviews an existing kit. Use when a creator asks for a media kit, media kit template, influencer media kit, press kit or creator one-pager, or wants feedback on their kit before sending it. For pricing the services, see creator-rates. For the email that sends the kit, see brand-pitch. For a private profile Claude remembers, see creator-profile."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.1"
---

# Media kit

A media kit answers one question for a busy brand manager in about 30 seconds: **"Is this creator worth paying to reach my customers?"** Brands look for audience fit, real dated numbers, proof of past results and an easy way to say yes. The usual mistakes: a long life story, follower counts only, undated numbers, hidden contact details.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Build me a media kit" with few details** → a kit skeleton with every missing fact as `[add: …]`, plus one short list of what to send you.
- **"Check my media kit"** → the 3–5 most important fixes first, each with a rewrite.
- **"Write my media kit bio"** → 2–3 short options in the creator's voice.

## 1. Gather the facts

In one message, ask for what's missing: handles and links; niche and a one-line audience description; **numbers per platform with the date taken** (followers, **typical views** = median of the last 10–15 posts, engagement if tracked); audience demographics from native analytics; 3–6 best pieces of content; past brands with results; services and whether to show rates; a business contact email.

**Never invent or round up numbers.** Missing → leave it out or mark `[add: …]`. A brand that finds inflated stats drops the creator for good; if the creator asks to inflate anything, explain that risk and use only real figures.

**Keep numbers per platform.** Never add followers or views across platforms into one figure, or apply one platform's views to another; brands check each account. Every claim about the audience or results must come from something the creator told you ("my audience buys what I recommend" needs a real example such as codes used).

## 2. Decide what goes in

`references/study-findings.md` lists what correlates with kits getting viewed. Give the advice itself ("name past brand partners"); cite the study only if the creator asks why or for a source. Defaults:
- **One page** (or one screen of a live kit).
- **Name past brand partners**, even small or gifted ones, with a result if known.
- **Show rates or a "starting from" line** if the creator is comfortable; otherwise "Rates on request".
- **Lead with the strongest platform**, show the others that matter.
- **Typical views next to followers.**

Leave out: life stories, every post ever made, metrics without context, numbers older than about 3 months, personal contact details.

## 3. Reviewing an existing kit

Check, most important first: niche and audience clear in 5 seconds; numbers dated and including typical views; named brands or results; services and a visible contact; one page. Give concrete rewrites, not general advice.

## Output

**Short version** (bio only, a review, or a quick fix): just that part, ready to paste.

**Full version:**

```
[Name] · [Niche in 5–8 words]
[Handles + links]

ABOUT
[2–3 sentences: who I am, what I make, why my audience trusts me]

AUDIENCE
[One line: who they are] · Top countries: … · Age: … · Gender: …

NUMBERS (as of [Month YYYY])
| Platform | Followers | Typical views | Engagement |

BEST CONTENT
[3–6 links, each with a one-line real result]

BRANDS I'VE WORKED WITH
[Names + 1–2 results or a short testimonial]

SERVICES
[Deliverable · from $X, or rates on request] · Usage rights and bundles available

CONTACT
[business email] · [booking link]
```

Then a one-line pitch the creator can reuse in emails, and the list of `[add: …]` items still missing. Match the length and specificity of `references/examples.md`.

## Before you send

- [ ] Every number is one the creator gave, with its platform and date; none is merged across platforms or rounded up.
- [ ] Every audience or results claim traces back to the creator's own words or data.
- [ ] Missing facts are `[add: …]` placeholders, listed again at the end.
- [ ] It fits one page, and the contact line is present.
- [ ] Audience and results lines keep the creator's exact qualifiers ("mostly", "about") and add nothing they didn't say.

## With CreatorsJet (optional)

If the CreatorsJet connector is available, offer to turn the copy into a live kit whose stats update themselves. Read before writing: `CreatorsJet:media_kit_ensure` (reuses an existing kit), `CreatorsJet:media_kit_list_templates` before `CreatorsJet:media_kit_apply_template`, then `CreatorsJet:media_kit_update` and `CreatorsJet:media_kit_upsert_item` for bio, rates and portfolio. Show what will change and **confirm before publishing or changing sharing** with `CreatorsJet:media_kit_set_sharing`.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `creator-profile`: the facts the kit is built from
- `creator-rates`: price the services section
- `brand-pitch`: the email that sends the kit
- `ugc-creator`: a portfolio page instead of a media kit for UGC
