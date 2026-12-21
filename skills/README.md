# Скиллы Claude для контента (TikTok и др.)

Скачано 2026-12-21. Все три набора под MIT / открытой лицензией (см. LICENSE в каждой папке).

| Папка | Источник | Коммит | Что внутри |
|---|---|---|---|
| `tiktok-skills/` | github.com/sergebulaev/tiktok-skills | f828d0b | 8 скиллов TikTok: хуки первых 3 секунд, подписи, тренды, контент-план на неделю, профиль, аудитория, репурпосинг, «очеловечивание» текста |
| `content-creator-skills/` | github.com/CreatorsJet/content-creator-skills | c40aac1 | 27 скиллов: TikTok (рост, тренды, TikTok Shop), Instagram, YouTube, сценарии коротких видео, хуки, хэштеги, бренд-сделки, медиакит |
| `anthropic-skills/` | github.com/anthropics/skills | c82f95b | Официальные скиллы Anthropic: skill-creator, frontend-design, canvas-design, docx/pptx/xlsx/pdf и др. |

## Важно
- `tt-audience-insights` использует Apify (нужен свой токен), публикация в `tiktok-skills` идёт через сторонний сервис Publora (нужен API-ключ). Без ключей скиллы работают только как помощники по тексту.
- Это сторонний код — перед подключением прочитайте SKILL.md.

## Как установить в Claude Code
Скопируйте папку нужного скилла (с файлом SKILL.md) в `~/.claude/skills/<имя>/` (для всех проектов) или в `.claude/skills/<имя>/` проекта. Пример:

    cp -r skills/tiktok-skills/skills/tt-hook-scripter ~/.claude/skills/

В claude.ai: Настройки → Capabilities → Skills → загрузить ZIP папки скилла.
