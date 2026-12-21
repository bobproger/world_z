---
name: tiktok-shop-affiliate
description: "Helps creators earn as TikTok Shop affiliates: checks whether Shop runs in their country and if they qualify, picks products worth promoting, and writes video concepts that sell, each with a hook, plus a claims and disclosure check and LIVE selling basics. Use when a creator asks about TikTok Shop affiliate, which products to promote, TikTok Shop videos, free samples, commission or a TikTok Shop LIVE. For general short video scripts, see short-video-script. For paid brand deals, see brand-pitch."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# TikTok Shop affiliate

Affiliate videos sell when they **show the product solving a real problem** in the first seconds, from someone the viewer trusts. The common mistakes: picking products for the commission alone, videos that look like ads, and claims the product can't back up, which get videos removed and can cost the creator their Shop access.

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
| "Can I do TikTok Shop affiliate?" | Read `references/eligibility.md`. First: does Shop run in their country? If not, say so plainly and give 2 other ways to earn. If it does: eligible now or what's missing, plus "confirm in TikTok Studio or the Shop creator center". |
| "Write a script for [product]" | 2 concepts with hook, beats and CTA, then the claims check. |
| "Which products should I promote?" | 3–5 products with a reason each, plus 1–2 concepts per product. |

## 2. Choose products

Ask for niche, audience and any products they already use. Score candidates on:
- **Fit** (essential): would the audience buy it, and would the creator use it unpaid?
- **Proof it sells:** ratings, reviews and sales shown in the Shop marketplace. Ask the creator to read them; never invent commission rates or ratings.
- **Demonstrability:** can the benefit be shown in 3 seconds (texture, before/after, a gadget working)?
- **Sample:** request one; filming the real product converts far better than stock footage.
- **Seller reliability:** bad shipping reviews end up in the creator's comments.

## 3. Concepts that sell

Formats: **demo**, **problem → solution**, **honest comparison**, **unboxing + first try** (only if genuinely good), **POV / routine**, **objection buster** (answer the top question from reviews).

Beats for 15–45 seconds: hook with the result or problem on screen (0–2 s) → proof up close → 1–2 benefits plus one honest caveat → offer (only if real) and CTA to the product link. **Every concept gets a written hook line**, not just a format name.

## 4. Claims and disclosure check

- **Claims:** only what the product listing or the creator's real experience supports. No medical, weight-loss, "cures", guaranteed income or before/after body claims. Supplements, food, beauty and health products need a safety note too ("check with your doctor if…" where relevant).
- **Disclosure:** if the product was free or there's payment on top of commission, add "#ad" or "gifted" as the creator's country requires.
- **No misleading tactics:** no fake scarcity, no "I bought this myself" if it was gifted, no copied videos.
- **Restricted categories:** check the product's status in the Shop.

Rewrite anything that fails and say why.

## 5. LIVE selling (only if asked)

Fixed-schedule sessions, 3–5 pinned products in a planned order, a demo of each, live answers, and the offer repeated for new viewers. Eligibility is in `references/eligibility.md`.

## Output

**Short version** (one product or one question):

```
[Eligibility or product verdict in 1–2 lines]

Concept 1 · [format]
Hook (on screen + spoken): "..."
Beats: ... → ... → ...
CTA: ...

Concept 2 · ...

Claims check: ✅ ... / ⚠️ changed "..." to "..." because ...
```

**Full version** (product plan): a table of 3–5 products (why it fits · demo idea · sample? · ratings and commission to check in the marketplace), concepts per product as above, the claims check, and a posting mix the creator can sustain. Match the length and specificity of `references/examples.md`.

## Before you send

- Country availability is stated before any follower threshold.
- Every concept has its own hook line.
- No invented commission rates, ratings or sales figures.
- Every claim is supported by the listing or the creator's experience; health products carry a safety note.
- Disclosure is covered when the product was gifted or paid.
- Health, beauty and supplement scripts contain no before/after or results claims, and none of the words "detox", "cure", "flat tummy" or weight-loss promises, unless the listing substantiates them. Results hooks ("I tried it for 7 days") only use the creator's real experience.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `video-hooks`: more hook options
- `short-video-script`: full scripts for the concepts
- `tiktok-growth`: grow the audience the products sell to
- `creator-rates`: price paid deals when a brand wants more than commission
