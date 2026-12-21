<div align="center">

# Content Creator Skills

**Turn Claude into your creator team.**
Scripts people watch to the end, hooks, captions, content plans, comment replies, fair rates and brand-deal emails, in your own voice.

Free · No coding needed · Works in Claude, Codex, Cursor and 70+ AI agents

[![GitHub stars](https://img.shields.io/github/stars/CreatorsJet/content-creator-skills?style=flat&color=f5a97f)](https://github.com/CreatorsJet/content-creator-skills/stargazers)
[![Latest release](https://img.shields.io/github/v/release/CreatorsJet/content-creator-skills?color=f5a97f)](https://github.com/CreatorsJet/content-creator-skills/releases)
[![License: MIT](https://img.shields.io/badge/license-MIT-f5a97f)](LICENSE)

[Install](#install) · [What you get](#what-you-get) · [Try it](#your-first-5-minutes) · [All skills](#all-27-skills) · [FAQ](#faq)

</div>

---

## What is this?

A **skill** is a short playbook Claude reads before it helps you: the rules of each platform, what works, the traps to avoid and a worked example of a great answer. Install these once and Claude stops giving generic advice. It writes TikTok scripts with second-by-second beats, prices a brand deal with real rate-card data, and spots the clause in a contract that gives a brand your face forever.

You don't call skills by name. **Just ask Claude like you normally would** and it picks the right one.

<details>
<summary><b>See the difference</b>: "A brand offered me $50 for a TikTok plus usage rights 'in perpetuity, all media'. I have 18K followers and about 9K views per video. Fair?"</summary>

<br>

| Claude on its own | Claude with these skills |
|---|---|
| "No, that's not fair. The $50 is low… a TikTok sponsored post typically runs around $100–$300… Counter with $200–$250 to start." | "**No: $50 is low and 'in perpetuity, all media' is a rights grab.** At ~9K typical views, a fair range is $90–$270 for the video alone. Here are 3 options to send them: organic only, +3 months of ad usage, +6 months, each with a total and the lowest price to accept. Plus a ready-to-send reply." |
| Gives a single number to ask for | Prices the video, the ad usage and the exclusivity separately, so you can negotiate without dropping your price |

</details>

## What you get

27 skills in 5 packs. Start with the **Creator Toolkit**, then add your platforms.

| Pack | For | Try asking |
|---|---|---|
| 🧰 **Creator Toolkit** | Everyday work on every platform | "Write 5 hooks for my Reel about my 5am routine" |
| ▶️ **YouTube** | Channel launch, ideas, scripts, titles, SEO | "Script a 10-minute video on budget travel in Japan" |
| 📸 **Instagram** | Bio, carousels, Stories, growth | "Fix my bio, here it is: …" |
| 🎵 **TikTok** | Growth, trends, TikTok Shop | "This trend is everywhere, how do I do it for my baking account?" |
| 🤝 **Brand Deals** | Media kit, pitches, rates, contracts, delivery, UGC | "A brand offered $300 for a Reel. Fair?" |

## Install

### Claude.ai and the Claude desktop app (no coding)

**Option 1: add the marketplace (recommended, easiest to update)**

1. In Claude, open **Customize → Plugins → Add marketplace**.
2. Paste `CreatorsJet/content-creator-skills`.
3. Install **Creator Toolkit**, then the packs you need.

**Option 2: upload a pack**

1. Download a `pack-….zip` from the [latest release](https://github.com/CreatorsJet/content-creator-skills/releases/latest), e.g. `pack-creator-toolkit.zip`.
2. In Claude, open **Customize → Plugins → Upload plugin** and choose the file.

**Option 3: upload a single skill**

1. Download one skill zip from the [latest release](https://github.com/CreatorsJet/content-creator-skills/releases/latest), e.g. `youtube-script.zip`. Skill zips have no `pack-` prefix.
2. In Claude, open **Customize → Skills → + Create skill → Upload a skill**.

> [!NOTE]
> Skills need **code execution** turned on: **Settings → Capabilities**. On Team and Enterprise plans an admin may need to allow plugins first.

<details>
<summary><b>Claude Code</b></summary>

<br>

In a Claude Code session:

```text
/plugin marketplace add CreatorsJet/content-creator-skills
/plugin install creator-toolkit@content-creator-skills
```

Add more packs the same way: `youtube-creator`, `instagram-creator`, `tiktok-creator`, `brand-deals`.

From a terminal instead:

```bash
claude plugin marketplace add CreatorsJet/content-creator-skills
```

```bash
claude plugin install creator-toolkit@content-creator-skills
```

</details>

<details>
<summary><b>Codex, Cursor, GitHub Copilot, Gemini CLI and other agents</b></summary>

<br>

Needs [Node.js](https://nodejs.org) 22 or newer.

```bash
npx skills add CreatorsJet/content-creator-skills -g
```

`-g` installs for all your projects. Add `--skill youtube-script` for a single skill, or `-a claude-code` to target one agent.

</details>

<details>
<summary><b>Manual install</b></summary>

<br>

Copy any skill folder from [`plugins/<pack>/skills/`](plugins) into your agent's skills folder: `~/.claude/skills/` for Claude Code, `~/.agents/skills/` for most other agents.

</details>

## Your first 5 minutes

1. **Tell Claude who you are.** Type: *"Set up my creator profile."* Claude asks a few questions about your niche, audience, numbers and voice.
   - In Claude.ai, paste the profile it gives you into a **Project's instructions**, so every chat in that Project knows you.
   - In Claude Code and other coding agents, it's saved to `.agents/creator-profile.md` automatically.
2. **Ask for something you need this week:**
   - *"What should I post this week? I have about 5 hours."*
   - *"Turn this podcast transcript into TikToks."* (attach the file)
   - *"Reply to these comments in my voice."* (paste them)
3. **Keep going.** Each answer ends with a useful next step, like pricing the deal or writing the caption.

## All 27 skills

### 🧰 Creator Toolkit: `creator-toolkit`

| Skill | What it does | Try |
|---|---|---|
| [creator-profile](plugins/creator-toolkit/skills/creator-profile) | Remembers your niche, audience, numbers and voice for every other skill | "Set up my creator profile" |
| [video-hooks](plugins/creator-toolkit/skills/video-hooks) | Writes and scores hooks for the first 3 seconds (words, on-screen text, first frame) | "My Reel's first 3 seconds are boring, fix them" |
| [short-video-script](plugins/creator-toolkit/skills/short-video-script) | TikTok, Reels and Shorts scripts, beat by beat, with a shot list | "TikTok script for my morning routine" |
| [caption-and-hashtags](plugins/creator-toolkit/skills/caption-and-hashtags) | Captions for each platform, 3–5 hashtags, #ad disclosure, alt text | "Caption for this beach pic" |
| [comment-and-dm-replies](plugins/creator-toolkit/skills/comment-and-dm-replies) | Replies to comments and DMs in your voice, handles trolls, comment-to-DM flows | "How do I reply to this hate comment?" |
| [text-posts](plugins/creator-toolkit/skills/text-posts) | LinkedIn posts, X and Threads posts, newsletters and subject lines | "Turn this idea into a LinkedIn post" |
| [content-calendar](plugins/creator-toolkit/skills/content-calendar) | What to post today, this week or this month, sized to the time you have | "What should I post this week?" |
| [video-repurposing](plugins/creator-toolkit/skills/video-repurposing) | Long video, podcast or blog → ranked clips with real timestamps, carousel, thread | "Cut my 1-hour livestream into clips" |
| [analytics-review](plugins/creator-toolkit/skills/analytics-review) | Reads your stats and tells you what to do more of | "Why are my views down?" (attach a screenshot) |

### ▶️ YouTube Creator Skills: `youtube-creator`

| Skill | What it does | Try |
|---|---|---|
| [youtube-channel-launch](plugins/youtube-creator/skills/youtube-channel-launch) | Niche, channel name, first 10 videos, path to monetization | "I want to start a faceless YouTube channel" |
| [youtube-video-ideas](plugins/youtube-creator/skills/youtube-video-ideas) | A ranked list of video ideas with real demand behind them | "I ran out of video ideas" |
| [youtube-script](plugins/youtube-creator/skills/youtube-script) | Long-form scripts that hold viewers, with B-roll notes and chapters | "Script a 10-minute video on budgeting" |
| [youtube-title-thumbnail](plugins/youtube-creator/skills/youtube-title-thumbnail) | Title + thumbnail ideas, critiques and A/B tests | "Title ideas for 30 days of cold plunges" |
| [youtube-seo](plugins/youtube-creator/skills/youtube-seo) | Description, chapters and tags, checked against YouTube's limits | "Description and tags for my video" |

### 📸 Instagram Creator Skills: `instagram-creator`

| Skill | What it does | Try |
|---|---|---|
| [instagram-bio](plugins/instagram-creator/skills/instagram-bio) | Bio, searchable name, link in bio and Highlights | "Fix my bio" |
| [instagram-carousel](plugins/instagram-creator/skills/instagram-carousel) | Slide-by-slide carousels people save and share | "Carousel on 5 mistakes new runners make" |
| [instagram-stories](plugins/instagram-creator/skills/instagram-stories) | Story sequences that get replies, clicks and sales | "Story ideas for my product launch" |
| [instagram-growth](plugins/instagram-creator/skills/instagram-growth) | How Instagram ranks posts, your best times to post, a 30-day plan | "How do I get more followers on Instagram?" |

### 🎵 TikTok Creator Skills: `tiktok-creator`

| Skill | What it does | Try |
|---|---|---|
| [tiktok-growth](plugins/tiktok-creator/skills/tiktok-growth) | Profile, For You feed, TikTok search, posting times, monetization | "Best time to post on TikTok?" |
| [tiktok-trends](plugins/tiktok-creator/skills/tiktok-trends) | Adapts trends and sounds to your niche (also for Reels and Shorts) | "What's trending, and how do I use it?" |
| [tiktok-shop-affiliate](plugins/tiktok-creator/skills/tiktok-shop-affiliate) | Picks products and writes TikTok Shop videos that sell | "Which products should I promote on TikTok Shop?" |

### 🤝 Brand Deals for Creators: `brand-deals`

| Skill | What it does | Try |
|---|---|---|
| [media-kit](plugins/brand-deals/skills/media-kit) | A media kit brands actually reply to | "Build me a media kit" |
| [brand-pitch](plugins/brand-deals/skills/brand-pitch) | Finds brands that fit, writes pitches and follow-ups, spots fake brands | "Is this brand legit?" (paste the email) |
| [creator-rates](plugins/brand-deals/skills/creator-rates) | Rates and quotes from 263 real rate cards, with usage and exclusivity priced separately | "How much should I charge for a Reel?" |
| [contract-review](plugins/brand-deals/skills/contract-review) | Flags risky clauses (incl. AI and likeness rights) and drafts your reply | "Can you check this contract?" (attach it) |
| [brand-deal-delivery](plugins/brand-deals/skills/brand-deal-delivery) | From signed to paid: deliverables, approvals, recap report, invoice, late payment | "The brand hasn't paid in 60 days" |
| [ugc-creator](plugins/brand-deals/skills/ugc-creator) | Start UGC with zero followers: niche, portfolio, finding brands | "How do I become a UGC creator?" |

## Works even better with CreatorsJet (optional)

Every skill works on its own. If you also connect [CreatorsJet](https://www.creatorsjet.com) to Claude, some skills can use your real account data. To connect, add `https://api.creatorsjet.com/mcp` as a custom connector (in Claude: **Customize → Connectors → Add custom connector**). The [setup guide](https://www.creatorsjet.com/mcp) walks you through it.

- **creator-profile** fills itself in from your accounts.
- **media-kit** publishes a live kit that keeps its stats up to date.
- **creator-rates** saves your rate card to your kit.
- **brand-pitch** reads your incoming brand requests and searches the sponsor directory. Sponsor search is included with Creator Max and paid agency plans.

Claude always asks before changing anything in your account.

## How we test

Every skill ships with test requests. In our latest full run (v2.0, 81 real-world creator requests across all 27 skills, each answered with and without the skills, then graded against 387 written checks), answers with the skills passed **98% of checks against 81%** without them. Without the skills, the most common failures were made-up prices, results and details, missing structure, and ignored platform limits.

| Pack | With skills | Without |
|---|---|---|
| 🧰 Creator Toolkit | 98% | 77% |
| ▶️ YouTube | 99% | 75% |
| 📸 Instagram | 95% | 79% |
| 🎵 TikTok | 98% | 84% |
| 🤝 Brand Deals | 99% | 91% |

The skills also follow some rules on every answer:
- They never make up your stats, results, quotes, trends or email addresses.
- Platform rules and limits are kept in dated notes and re-checked before each release.
- Rate data comes from 11,934 real media kits and 263 rate cards (CreatorsJet, November 2026).

## FAQ

**Do I need to code?** No. In Claude.ai you install from the menu; no terminal needed.

**Is it free?** Yes, the skills are free and MIT-licensed. You need a Claude plan that supports skills and code execution (or another agent that supports skills).

**Does it work in ChatGPT?** We haven't tested it in the ChatGPT app. It works in OpenAI's Codex, and in Claude, Cursor, GitHub Copilot, Gemini CLI and other agents that read Agent Skills.

**Will it post or send anything for me?** No. It writes drafts. Nothing is posted, sent or changed without you.

**Which languages?** Answers follow the language you write in. Platform advice is written for English-speaking markets.

**Does it know what's trending right now?** Only if Claude can browse the web. Otherwise it helps you adapt the trends you've spotted and tells you where to look.

## Updating

- **Marketplace installs:** refresh the marketplace to get new versions. In Claude Code, run `/plugin marketplace update content-creator-skills` (auto-update is off by default for community marketplaces; you can turn it on in `/plugin`).
- **Zip uploads** don't update by themselves. Download the new zip from [Releases](https://github.com/CreatorsJet/content-creator-skills/releases) and upload it again.
- **npx installs:** run `npx skills update`.

Want to hear about new skills? Click **Watch → Custom → Releases** at the top of this page.

## Contributing

Ideas, fixes and new skills are welcome. Open an issue, or read [CONTRIBUTING.md](CONTRIBUTING.md) and run `python3 scripts/validate.py` before sending a pull request.

If these skills save you time, **⭐ star the repo**. It helps other creators find it.

## License

[MIT](LICENSE) © CreatorsJet
