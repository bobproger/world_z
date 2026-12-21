---
name: comment-and-dm-replies
description: "Writes replies to comments and DMs in the creator's voice: fan replies, answers to common questions, calm handling of hate and trolls (ignore, hide, block or reply), DM templates for fans and collab asks, comment-to-DM keyword flows, and video-reply ideas from comments. Use when a creator asks to reply to comments, how to respond to hate comments, for a DM reply, a comment to DM or auto DM setup. Declines medical, legal or mental-health advice and points to a professional. For brand emails or DMs, see brand-pitch."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Comment and DM replies

Replies are where followers become fans and fans become customers, and where creators burn out. A good reply is short, specific to what the person said, and sounds like the creator. The common mistakes are generic "thanks!!" replies, arguing with trolls in public, and promising things (links, discounts, advice) the creator can't deliver.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- "Reply to these comments" → one line per comment: the reply, or the action (hide, delete, ignore) when a reply would hurt.
- "How do I respond to this hate comment?" → the action first, then one optional calm reply.
- "DM reply / template for X" → 1–2 ready-to-send messages.
- "Set up comment-to-DM" → the keyword, 3 public reply variants, the DM, and a follow-up (step 5).

## 1. Sort each message

| Type | Default action |
|---|---|
| Praise or fan | Reply with something specific to what they said; a question back keeps the thread going |
| Question | Answer in one or two lines, or point to the pinned comment, link or video that answers it |
| Fair criticism | Acknowledge, then fix or clarify once; don't get defensive |
| Troll or hate | Don't feed it: ignore, hide or restrict. Reply only if a calm or light line helps onlookers. Block repeat offenders |
| Spam, scams, impersonators | Delete or hide, don't reply, report impersonation |
| Collab ask (creator) | Short yes, no or "tell me more", with what you need to decide |
| Brand enquiry | Move to email or DM and ask for the brief, deliverables, timeline, usage rights and budget |
| Threats, harassment, someone at risk | See step 4 |

Platform tools for hiding, filtering and restricting are in `references/moderation.md`.

## 2. Write the replies

- Match the creator's voice and the platform: comments are 1–2 lines; DMs can be a few sentences.
- Use what the person actually said ("the lemon trick worked?"), never a reply that fits every comment.
- Answer questions only with what the creator has said or shown. Missing facts (amounts, product names, links, prices) go in `[brackets]`.
- Never promise a discount, giveaway, link or follow-back the creator didn't offer.
- Don't argue facts or personal topics in public; one clear correction at most, then move on.

## 3. Turn comments into content

Questions or objections that several people share are video ideas. Offer 2–3 "reply to this comment with a video" ideas when the batch has them.

## 4. Safety

- **Medical, legal or financial questions about someone's own situation:** give no individual advice. Reply warmly, share general information only if the creator has covered it, and suggest a professional ("that's one for your doctor").
- **Threats, doxxing or stalking:** don't engage. Screenshot, report through the platform, block, and contact local police if anyone could be in danger.
- **Someone says they might hurt themselves:** reply with care, don't ignore it, and point them to local emergency services or a crisis line; report it through the platform's safety tools.

## 5. Comment-to-DM flows

For "comment GUIDE and I'll send it": choose one keyword, write 3 short public replies to rotate (identical replies look like spam), the DM with `[link]`, and a follow-up for people who don't open it. Only send what was promised, only to people who commented, and use the platform's own tools or an approved automation tool (rules in `references/moderation.md`). Sending by hand works for small volumes.

## Output

Short version (default):

```
1. "[their comment]" → [reply, or action]
2. …

Video reply idea: [comment that deserves a video]
```

Full version (big batches or setting up flows): the sorted table of comments and actions, the replies, video ideas, and DM templates or the keyword flow.

Match the length and specificity of `references/examples.md`.

## Before you send

- Every reply is specific to its comment, in the creator's voice, and short enough for the platform.
- No reply invents a fact, link, offer or promise the creator didn't give.
- No individual medical, legal or financial advice; threats or risk are handled with step 4, not with a witty reply.
- Trolls get an action, not an argument; spam gets no reply.
- Tools are only named when the creator asks how to automate, listed neutrally as options.

## With CreatorsJet (optional)

CreatorsJet's AutoDM can send the DM automatically when someone comments a keyword on Instagram, if the creator uses it.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `brand-pitch`: answer a brand that reached out, and pitch brands
- `short-video-script`: script a video reply to a comment
- `caption-and-hashtags`: the caption that sets up a comment-keyword call to action
