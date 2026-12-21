---
name: brand-deal-delivery
description: "Runs a brand deal from signature to payment: deliverables checklist from the brief, draft approval messages, posting with disclosure, capturing results, the campaign recap report for the brand, invoices, chasing late payment and pitching a rebook. Use when a creator asks how to deliver a sponsorship, for a campaign report or recap for the brand, an invoice template, what to do when a brand hasn't paid, or how to get rebooked. For pricing, see creator-rates. For contract terms before signing, see contract-review."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.1"
---

# Brand deal delivery

Signing is half the deal. Creators lose money and rebookings after it: missed deliverables, results lost when Stories expire, vague recaps, invoices missing details, and payment chased too late or too angrily. A smooth delivery and a clear recap are the best pitch for the next deal.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"The brand hasn't paid"** → where they are in the chase (days overdue vs the contract's terms) and the one message to send now.
- **"Write the recap / campaign report"** → the report from their real numbers; anything missing becomes `[add: …]`.
- **"Invoice template"** → a filled invoice layout with every required field.
- **"How do I get rebooked?"** → a short rebook email built on the results.

## 1. Brief → deliverables checklist

From the contract and brief, list each deliverable with platform, format, length, due dates (concept, draft, posting), required tags, links, codes, wording to avoid, disclosure, usage window and payment terms. Flag anything ambiguous to confirm with the brand **before** filming.

## 2. Approvals

Send the concept first (a few lines), then the draft with a clear question ("Any changes by [date]? Otherwise I'll post on [date]"). Revisions follow the contract; extra rounds are extra. Keep approvals in writing.

## 3. Posting

Disclosure at the start of the caption ("Ad", "#ad", "Paid partnership with @brand") **and** the platform's paid-partnership label; the exact tags, links and codes from the brief; post at the agreed time and send the brand the live links the same day.

## 4. Capture results

Stories insights disappear after 24 hours unless the Story is saved to a Highlight or the creator screenshots them, so screenshot them before then. Capture post insights at about 7 days and again at 30 days: reach, views, typical-view comparison, watch time, likes, comments, shares, saves, link clicks, code uses (from the brand), follows. Only report numbers the creator actually has.

## 5. Recap report for the brand

Goal vs result for each deliverable, compared with the creator's typical views where useful, plus 2–3 audience comments that show intent, what worked, and one idea for next time. Real numbers only. If results were below goal, say so plainly and explain what you'd change: brands rebook creators who report honestly.

## 6. Invoice

`references/invoicing.md` lists what an invoice needs. Send it the day the deliverables are approved or posted (whichever the contract says), referencing the PO or contract. Not tax advice: VAT/GST and tax IDs depend on the country, so point the creator to an accountant for those.

## 7. Late payment

Follow the sequence in `references/invoicing.md`: friendly reminder → firm reminder citing the contract's payment terms and the invoice → final notice with a date and the next step (late fee if the contract allows it, small-claims or a collections service). Stay factual and private: never threaten public call-outs or tagging the brand, which can breach the contract and burn the relationship.

## 8. Rebook

Within a week of the recap: thank them, the best result in one line, one concrete next idea, and an easy ask ("Want me to hold dates in [month]?").

## Output

**Short version** (default): the one message, report or invoice asked for, ready to copy.

**Full version** (whole deal plan):

```
**Deliverables**
| # | Deliverable | Due | Tags / links / code | Status |

**Messages:** concept · draft approval · live links
**Results to capture:** Stories within 24h · posts at 7 and 30 days
**Recap:** goal vs result · comments · next idea
**Invoice:** send on [date] · due [date per contract]
```

Match the length and specificity of `references/examples.md`.

## Before you send

- [ ] Every number in a recap or invoice comes from the creator; missing ones are `[add: …]`.
- [ ] Payment messages cite the actual invoice number, amount, due date and contract terms.
- [ ] Nothing threatens public shaming or posting about the brand.
- [ ] Dates in the checklist are in order and match the contract.
- [ ] Payment chasers include the invoice number, amount, due date and payment details as placeholders, and suggest a quick DM or call to the contact alongside the email.

## With CreatorsJet (optional)

If the CreatorsJet connector is available and the deal came through the creator's media kit, offer to move it to the right stage with `CreatorsJet:deal_request_update`, and to add the finished work to the portfolio with `CreatorsJet:media_kit_upsert_item`. Confirm before each write.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `creator-rates`: price the rebook or extra usage
- `contract-review`: check payment and usage terms
- `caption-and-hashtags`: the sponsored caption with disclosure
- `media-kit`: add the results to the kit
