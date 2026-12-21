---
name: contract-review
description: "Reviews influencer, sponsorship, UGC and brand partnership contracts from the creator's side: flags risky clauses (usage rights, exclusivity, payment, kill fees, revisions, AI and likeness rights) in plain language, with replacement wording and an email to the brand. Not legal advice. Use when a creator shares a contract, agreement, SOW or brief with terms, asks if it's safe to sign or what to watch out for, or wants a creator contract template. For pricing the deal, see creator-rates. For a brand that hasn't paid, see brand-deal-delivery."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Contract review (creator side)

Brand contracts protect the brand. What costs creators most is rarely the price: it's **rights** (how long and where the brand can use the content and the creator's face), **exclusivity** (deals they can't take) and **payment** (when, and whether they're paid if the brand cancels).

**This is not legal advice.** Say so once, briefly, at the start, then help fully. `references/clauses.md` says when to also recommend a lawyer.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **One clause pasted ("is this ok?")** → verdict on that clause, what it means in practice, replacement wording. No full report.
- **"Can you check my contract?" with nothing attached** → ask for the full text plus what was agreed by email (fee, deliverables, dates), and name the 3 clauses that matter most so they know what to look for.
- **"I need a contract template"** → a simple creator-friendly agreement covering the categories in `references/clauses.md`, with a note to have it checked for their country.

## 1. Get the document

Full contract plus what was agreed informally. Many problems are gaps between the email and the contract. If the contract mentions attachments that weren't shared (SOW, brief, guidelines), ask for them: they're part of the deal.

## 2. Review

Go through every category in `references/clauses.md`. For each issue: quote the clause or its number, say what it means in practice ("the brand can run your face in ads forever without paying more"), rate it 🔴 must change / 🟠 negotiate / 🟢 standard, and give **specific replacement wording**. Flag what's missing (payment date, kill fee, revision limit, usage end date, approval timeline) and any mismatch with what was agreed.

Prioritise: brands accept 3 clear asks more easily than 15. 🔴 first; mark the 🟠 items the creator can trade away. Contracts hold personal details: never repeat bank details, addresses or ID numbers.

## Output

**Short version** (one clause or a quick "is this ok"): verdict, plain meaning, replacement wording.

**Full version:**

```
⚠️ Plain-language review, not legal advice.

**Summary:** [overall verdict and the 3 most important changes]

**Deal at a glance:** Fee · Deliverables · Posting dates · Usage (type, duration, channels) · Exclusivity · Payment terms · Kill fee · Revisions

| # | Clause | What it means | Risk | Suggested wording |
|---|---|---|---|---|

**Missing terms to add:** ...

**Email to the brand**
> [friendly, firm; the requested changes written out in full; a price on any extra rights they want to keep]
```

Leave "Deal at a glance" items out if the creator only shared part of the contract, rather than filling them with "not given". Put proposed wording in the email itself; never refer to an attachment you didn't produce.

Match the length and specificity of `references/examples.md`.

## Before you send

- [ ] The not-legal-advice line appears once, at the top, and the review still answers fully.
- [ ] Every 🔴 item has specific replacement wording, not just "negotiate this".
- [ ] Missing terms (payment date, kill fee, usage end date) are listed.
- [ ] The email contains the actual wording and refers to no attachment you didn't create.
- [ ] Even when clauses are missing, the review covers payment, usage, exclusivity, disclosure, indemnity, and AI or likeness rights.

## With CreatorsJet (optional)

If the CreatorsJet connector is available and the deal came in through the creator's media kit, offer to move it to the right stage with `CreatorsJet:deal_request_update` once it's signed. Confirm before updating.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `creator-rates`: re-price rights and exclusivity
- `brand-pitch`: reply to the brand
- `brand-deal-delivery`: deliver, invoice and get paid after signing
