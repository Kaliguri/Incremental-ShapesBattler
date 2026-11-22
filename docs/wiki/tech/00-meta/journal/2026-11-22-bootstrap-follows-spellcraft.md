---
title: "Journal - Bootstrap Follows Spellcraft"
date: 2026-11-22
tags: [bootstrap, infra]
---

**Решили:** проект заведён лёгким каркасом по образцу Spellcraft: стек VContainer, MessagePipe,
UniTask, LitMotion, Cinemachine, Input System, Localization, Newtonsoft, Unity MCP плюс Burst,
Collections, Mathematics под массовку. Из шаблона убраны Visual Scripting, Collab и Multiplayer
Center. Перенесены хуки (`deny-broad-staging`, `guard-asset-writes`), `compile-check.ps1` и
`unity-cli.ps1`, правила кода и чеклист среды. Боевой код Guildmaster не переносится.

**Почему:** полная инфраструктура Guildmaster выросла из его шрамов, которых здесь нет. Боёвка
Guildmaster (лента боя, тики показа) решает задачи коопа и реплея — для толпы на 10 000 фигур это
лишний вес. Из Spellcraft позже возьмём шейдеры магии (`MagicCircle`, `ComicParticle`,
`ComicMagic`), без комикс-контура: стиль We March as One чистый, а id-проход на 10 000 экземпляров —
лишняя цена.

**Сказано:** «Лёгкий, как Spellcraft (рекоменд.)» (22.11.2026, опросник) и «Хотя лучше боевку вообще
не переносить, хихи. Но мб чет полезное все-таки будет!» (22.11.2026).

**Грабли:** `com.unity.ai.navigation` из шаблона оставлен — не используется, но и не мешает.

**Владелец правды:** `Packages/manifest.json`, `.claude/settings.json`.
