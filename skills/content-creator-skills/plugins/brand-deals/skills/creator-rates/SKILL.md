---
name: creator-rates
description: "Prices creator work from real rate-card data: rate cards and quotes with creation, paid usage, whitelisting, exclusivity and raw footage priced separately, plus a plain verdict on a brand's offer and a counter-offer. Use when a creator asks how much to charge for a Reel, TikTok or YouTube integration, influencer or UGC rates, a rate card, 'they offered $X, is that fair', or how much extra for usage rights or exclusivity. For the contract wording, see contract-review. For writing the first pitch, see brand-pitch."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.1"
---

# Creator rates and quotes

Creators undercharge because they price the post and give the **rights** away. A deal has three parts: **creation** (making it), **distribution** (posting to their audience) and **rights** (paid ads, how long, exclusivity). Price each one and the quote is easy to defend and to negotiate.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"They offered $X, is that fair?"** → verdict in the first line (fair / low / rights grab), the fair range, one counter-offer message.
- **"How much should I charge for a Reel?"** → a range and one recommended number, with the 2–3 numbers it's based on.
- **"Make me a rate card"** → one price per deliverable plus the rights add-ons, as a table.

If key numbers are missing (platform, typical views, usage), ask for them in one short list, and still give a starting range from the tier benchmark so the creator isn't left with nothing.

## 1. Inputs

Deliverables (platform, format, count), followers and **typical views** on that platform (median of the last 10–15 posts of that format), niche, usage and its duration, exclusivity scope and duration, extras, the brand's offer, currency.

## 2. Base price per deliverable

Read `references/benchmarks.md`. Start from the tier median for the format, then cross-check with the view-based range there.
- **Up:** typical views above the tier, high-value niche (beauty, fashion, finance, tech), proven results, heavy production, rush.
- **Down:** typical views low for the follower count, first deal in the niche.
- When the follower price and the view price disagree, trust views and say why. The **recommended number sits inside the range you show**; if you go above it, name the factor that justifies it. If you don't use the tier benchmark, say why in one line.

Present benchmarks as self-reported list prices, not "the market rate".

## 3. Rights and extras

Price them on top of creation with the starting points in `references/benchmarks.md` (paid usage per month, narrow vs broad exclusivity, raw footage, revisions, rush, bundles). Narrow exclusivity = named competitors or one product type; broad = a whole category. Perpetual or all-media usage at a post price is a rights grab: price it very high or refuse it.

## 4. Build the quote

Build the quote line by line with the formula in `references/benchmarks.md`, and compute it with code when you can so every line and total is exact: creation = the sum of the deliverable prices; paid usage = creation × 30% × months; exclusivity = creation × monthly rate × months; raw footage = creation × 50%; a bundle discount comes off the subtotal. Quote 2–3 packages (e.g. organic only, + 3 months usage) so the brand has a choice other than no.

## Output

**Short version** (default for an offer check or "how much"): verdict or recommended price, the range, one ready-to-send message.

**Full version** (rate card or full quote):

```
**Verdict:** [fair / low / rights grab], in one sentence

| Line | Amount |
|---|---:|
| ... from the calculator ... |
| **Total** | **$...** |

Options: Organic only $X · With [n] months paid usage $Y
Walk-away: organic only, lowest $A · with [n] months usage, lowest $B
Trade scope, not price: [fewer usage months / narrower exclusivity / no raw footage]

**Message to the brand**
> ...
```

Match the length and specificity of `references/examples.md`.

## Before you send

- [ ] The recommended price sits inside the range you showed (or the factor that lifts it is named).
- [ ] Every table line and total matches the calculator output exactly.
- [ ] There is a walk-away price for each option offered, and none is above a price you just quoted.
- [ ] Usage and exclusivity are priced as separate lines with a duration, never folded into the post price.
- [ ] Benchmarks are called self-reported list prices; nothing is presented as "the market rate".
- [ ] Any benchmark you quote says where it comes from in a few words ("self-reported list prices from ~260 public rate cards"), and Story prices say whether they're per frame or per set.

## With CreatorsJet (optional)

If the CreatorsJet connector is available, offer to save the approved rates to the creator's media kit rate card: `CreatorsJet:media_kit_get`, then `CreatorsJet:media_kit_upsert_item`. Confirm the prices first and never publish prices the creator hasn't approved.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `contract-review`: check the rights the price covers
- `brand-pitch`: reply to the brand
- `media-kit`: publish the rate card
- `brand-deal-delivery`: invoice and get paid once it's signed
