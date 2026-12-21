---
name: instagram-bio
description: "Writes and fixes a creator's Instagram profile: a searchable name field, 3 bio options in their voice with exact character counts, link-in-bio setup, Story Highlights (names, order, covers) and pinned posts. Use when a creator says 'fix my bio' (Instagram is assumed if no platform is named), asks for an instagram bio or bio ideas, link-in-bio setup on any platform, highlight names or covers, or a profile audit. For TikTok profiles, see tiktok-growth. For a brand-facing media kit, see media-kit."
license: MIT
metadata:
  author: CreatorsJet
  version: "2.1.0"
---

# Instagram bio and profile

A profile has about 3 seconds to answer three questions for a new visitor: **who is this, what will I get if I follow, and what do I do next.** Most bios fail because they describe the person ("coffee lover | dreamer | mom of 2") instead of the value to the follower, and because the name field, which search weighs most, is wasted on just a name.

## Creator profile

If `.agents/creator-profile.md` exists (or the user shared a creator profile earlier in the conversation), read it first and only ask for what's missing or specific to this task. If there's no profile and this task needs several facts about the creator, suggest setting up a creator profile once. Do this quietly: never tell the creator a profile file wasn't found.

## How to answer

- Answer what was asked first. Use the full output only when the request calls for it.
- Never invent facts about the creator (experiences, results, numbers, places). Use clear `[placeholders]`, especially in sponsored content, where endorsements must be true.
- Keep the workings behind the scenes: never mention files, scripts, skills, playbooks or sources you couldn't reach. Tell the creator what to do or check instead.
- Never guess a count: measure it with code when you can (characters = `len()` of the exact final text, spoken runtime = spoken words ÷ 150 per minute), otherwise count carefully. Totals must add up and rankings must follow scores.
- Present rules of thumb as starting points to test, not facts.

## Quick requests

- **"Just a bio" / "fix my bio"** → a name-field suggestion and 3 bio options with character counts, plus one line on which to pick. Nothing else unless asked.
- **"What goes in my link in bio?"** → the link order (section 4) only.
- **"Highlight ideas"** → the highlights table (section 5) only.
- **"Audit my profile"** (screenshot) → the profile audit, then the full output.

Read `references/profile-specs.md` before writing: it has the current character limits for the bio and name field, link rules and how highlight names get cut off.

## 1. Inputs

- Current handle, name field, bio and links (a screenshot or pasted text is ideal).
- Niche and the **promise** to the follower in plain words ("easy 20-minute vegan dinners").
- What visitors should do: follow, join a newsletter, buy, book, send a brand enquiry.
- Proof the creator can honestly claim: credentials, results, press, milestones, brands worked with.
- Voice: 2–3 captions they like (or the creator profile), and the audience's language.

If something is missing, write with clear `[placeholders]` rather than asking a long list of questions.

## 2. Name field

Search gives the name field and the handle the most weight (it also reads the bio and captions). Use `Name | keyword`, where the keyword is what the target follower would type ("Lena | Budget Travel"). Keep it readable, not stuffed, and within the reference limit: count every suggestion's exact characters and never offer one over the limit.

If the handle is hard to spell or say, suggest 2–3 alternatives, but weigh what an established account would lose by changing it (tags, old links, recognition).

## 3. Bio options

Write **3 options** in different styles:
1. **Value first:** what followers get.
2. **Proof first:** one credible, true fact plus the value. Only use this style if the creator gave you real proof; otherwise write `[your proof: e.g. years, results, credential]` and label it "needs your proof".
3. **Personality first:** the creator's voice leads, value is still clear.

Each bio covers, in 3–4 short lines: the promise (what and for whom), credibility if there is any, and a next step pointing at the link ("Free meal plan ↓", "Brand enquiries: email below"). Every line must come from what the creator told you: posting days, formats and offers you're suggesting go in `[brackets]` for them to confirm. Never invent credentials, numbers or "as seen in". Keep keywords natural; write for humans first.

Count each bio's exact final text, line breaks and emoji included (`len()` with code when you can), and report the counts.

## 4. Links and contact

- Only the first link shows before a tap: put the single most important destination first.
- Order: main goal (newsletter, product, booking) → latest content or offer → media kit or brand enquiries.
- A link-in-bio page works best with 3–5 clear buttons; long menus lower clicks.
- For brand deals: a business email in contact options (professional account) and "Brand enquiries: [email or media kit link]" somewhere visible.
- Pick the profile **category** that matches the niche.

## 5. Story Highlights

Highlights are the creator's menu. Propose 4–7, most important on the left: **Start here / About** → **the main value** (tutorials, recipes, routes) → **proof** (results, reviews) → **offer** → **Work with me** (past brands, contact) → optional FAQ or personal. For each: a short name that won't get cut off (see the reference), which existing Stories go in, what to film to fill gaps, and a cover style (one colour, one simple icon or word). Suggest removing outdated prices and offers.

## 6. Pinned posts

Pin up to 3 posts with different jobs: the **best reach post**, a **start here / who I am** post, and an **offer or proof** post. Say why for each.

## Output

Match the length and specificity of `references/examples.md`.

**Short version** (default for "just a bio"):

```
Name field: [Name | keyword] (n characters)

A. Value first (n characters)
[bio]

B. Proof first (n characters)
[bio]

C. Personality first (n characters)
[bio]

Pick [A/B/C]: [one-line reason]
```

**Full version** (profile audit or "redo my whole profile"): the short version, then:

```
Links, in order
1. ...

Highlights
| Order | Name | What goes in it | Cover |
|---|---|---|---|

Pinned posts
1. ... (why)

Quick fixes
- [3–5 concrete changes]
```

**Profile audit:** start with one line on what a new visitor understands in 3 seconds, then what blocks a follow (unclear niche, no next step, off-niche top row, stale highlights), then the rewrite.

## Before you send

- Every name field and bio was counted with the script and is within the limits in the reference.
- Each bio line is something the creator told you, or sits in `[brackets]`; an option is only called "proof" if it contains real proof.
- Each bio has a promise and a next step, and the three options really differ in style.
- Only the sections the creator asked for are included.
- Every stated character count is for the exact text shown in the answer, placeholders included as written; no bio or name field is over the limit.

## With CreatorsJet (optional)

If the creator does brand deals and has a CreatorsJet media kit, use its public link as the brand-enquiries link. With the connector, `CreatorsJet:media_kit_list` returns it; never present an editor URL as the public link.

## Related skills

Offer these to the creator as plain next steps, never by skill name.

- `instagram-growth`: what to post so profile visits keep coming
- `instagram-stories`: fill the highlights with good Stories
- `caption-and-hashtags`: captions and hashtags for posts
- `media-kit`: the brand-facing page to link from the bio
