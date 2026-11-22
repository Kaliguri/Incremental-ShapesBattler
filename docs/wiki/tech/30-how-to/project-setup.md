---
title: "How-To - Project Setup"
status: ready
updated: 2026-11-22
tags: [how-to, setup]
---

# Чеклист среды

## Unity

- **Unity 6000.4.8f1**, URP (рендер-ассеты в `Assets/Settings/`, профиль — `PC_RPAsset`).
- Пакеты — `Packages/manifest.json`. Git-пакеты (VContainer, MessagePipe, UniTask, LitMotion, Unity
  MCP) тянутся при первом открытии: нужен `git` в `PATH`.
- Ветки: `master` — релиз, `dev` — работа. Коммит точечный, перечислением файлов.

## Unity MCP

1. В редакторе открыть `Window → MCP for Unity` — окно должно быть открыто, пока агент работает.
2. Сервер описан в корневом `.mcp.json` (`mcpforunityserver` через `uvx`, транспорт `stdio`).
   Нужен `uv`: `winget install astral-sh.uv`.
3. Проверка коннекта — ресурс `mcpforunity://instances`. Если открыто два редактора (например,
   Shapes Battler и Spellcraft), выбрать нужный через `set_active_instance`: у второго мост встаёт на
   следующий порт после `6400`.

## Проверка кода без редактора

```powershell
./scripts/compile-check.ps1        # сборки, задетые правками
./scripts/compile-check.ps1 -All   # все наши сборки
```

Скрипт берёт готовые команды компиляции из `Library/Bee`, поэтому работает только после того, как
редактор хотя бы раз собрал проект. Статус проверки — [[tech/00-meta/tech-debt|tech-debt]].

## Документация

- `docs/wiki/` — Obsidian-vault: «Open folder as vault» именно на эту папку, тогда ссылки и граф
  работают.
- Новый журналоподобный файл заводится только с понятным жанром — см. `CLAUDE.md`, «Где живёт
  правда».
