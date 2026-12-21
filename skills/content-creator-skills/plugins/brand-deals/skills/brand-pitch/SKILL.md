---
name: brand-pitch
description: "Helps creators land brand deals: brands that fit, the right contact role, personalised pitch emails and DMs, follow-ups when a brand goes quiet, replies to brands that reach out, and a scam check. Use when a creator asks how to get sponsors or brand deals, for a pitch email or outreach template, which brands to contact, how to follow up after being ghosted, how to answer a brand email, 'is this brand legit', or how to make money as a creator in general. For what to charge, see creator-rates. For UGC portfolios, see ugc-creator."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.1"
---

# Brand pitch

Brands say yes to pitches that are **about the brand**: short, specific, with one idea and real proof. The usual mistakes are pitching brands that don't fit the audience, sending "I love your brand, let's collab!", and leading with follower count instead of an idea.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Is this brand legit?"** → verdict first (looks real / red flags / scam), the signals behind it, what to ask or do next.
- **"Write a pitch to [brand]"** → one personalised email (or DM) ready to send.
- **"They ghosted me"** → one short follow-up that adds something new.
- **"A brand emailed me, how do I reply?"** → a reply that asks for the brief and budget before any price.
- **"How do I make money as a creator?"** → a short overview of the main income streams (brand deals, UGC, affiliate and shop links, platform payouts, own products), which fit their size now, and one first step. Offer the pitch as the next step.

## 1. What you need about the creator

Niche, platforms, followers and **typical views** per platform (median of recent posts; never round up or merge platforms), who the audience is, proof (past brands, codes used, clicks, saves), media kit link, and whether this is an influencer deal (posting) or UGC (content only).

## 2. Shortlist brands

Strongest fits, in order: brands the creator **already uses** or has shown organically; brands that already pay creators of similar size (their tagged and #ad posts, sponsors in the niche); small and mid-size brands that answer creators directly (big brands often go through agencies). Give 10–20, each with a one-line reason grounded in what the creator said. Never claim a brand "is looking for creators" or has a budget without evidence.

## 3. Find the right contact

Name the role (influencer marketing manager, creator partnerships, social media manager), and where small brands list it (partnerships@ or collabs@ address, creator form, founder). Never invent or guess an email address.

## 4. Write the pitch

Adapt a template from `references/templates.md`:
- **Subject:** specific and about them ("Reel idea for your spring launch, 32K home cooks").
- **First line:** something real about the brand, not "I hope this finds you well".
- **The idea:** 1–2 concrete concepts tied to the brand's goal (launch, awareness, sales, ads).
- **Proof:** 1–2 numbers that matter to this brand, exactly as the creator gave them, plus the media kit link.
- **Easy ask:** "Open to a quick chat?" or "Want rates for this?" No full rate card unless asked.
- **Length:** under 150 words for email, under 80 for a DM. One personalised version per brand.

## 5. Follow-ups

Follow-up 1 after 4–5 business days with something new (a fresh result, a new idea, a timely hook). Follow-up 2 a week later, leaving the door open. Then stop and note "retry in 3 months".

## 6. Inbound emails and scam check

Red flags: sender domain doesn't match the brand (a Gmail "brand"), no real website or social presence, asks the creator to pay (shipping, customs, "training", deposits), asks for logins, ID or bank details before a contract, asks to download an app or click a login link, overpayment-and-refund requests, pressure to decide today. One red flag means verify; two or more means treat it as a scam. Never suggest logging in through a link from the email.

For a real brand, reply by asking for the brief, deliverables, timeline, usage rights, exclusivity and budget before quoting. If the creator-rates skill is available, use it for the price; otherwise give a starting range and say usage is priced separately.

## Output

**Short version** (default): the one pitch, follow-up, reply or legit verdict that was asked for, ready to copy.

**Full version** (outreach plan):

```
| Brand | Why it fits | Contact role | Pitch angle |
|---|---|---|---|

**Pitch: [Brand]**
Subject: ...
...

Follow-ups: day [n] ... · day [n] ...
```

Match the length and specificity of `references/examples.md`.

## Before you send

- [ ] Every number in the pitch matches what the creator gave, per platform, not rounded up or combined.
- [ ] Each pitch has a brand-specific first line and a concrete idea; none is a name-swapped template.
- [ ] No email address, budget or "they're hiring creators" claim is invented.
- [ ] A legit check gives a verdict in the first line and never tells the creator to log in or pay.
- [ ] If the creator already shared a login or code with a suspected scammer, the answer starts with securing the account (change password, turn on two-factor, check login activity).

## With CreatorsJet (optional)

If the CreatorsJet connector is available: link the kit from `CreatorsJet:media_kit_get`; for inbound requests sent through the kit, read them with `CreatorsJet:deal_request_list` and `CreatorsJet:deal_request_get`; search brands and contacts with `CreatorsJet:sponsor_search_brands` then `CreatorsJet:sponsor_search_contacts` on plans that include the sponsor directory. Confirm the exact contact before any `CreatorsJet:sponsor_reveal_email`, since it uses credits. Sponsor search needs Creator Max or a paid agency plan.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `media-kit`: the link every pitch needs
- `creator-rates`: price the deal
- `contract-review`: check the agreement before signing
- `brand-deal-delivery`: run the deal once it's signed
