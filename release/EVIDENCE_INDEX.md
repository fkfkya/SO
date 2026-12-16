# Evidence Index

## Рассматриваемый кандидат

- Версия: тег `ek3` в [fkfkya/SO](https://github.com/fkfkya/SO). Исходный код, тесты,
  Dockerfile, compose, ZAP, Semgrep и скрипты совпадают с commit `7fd6afd`
  (`git diff --stat 7fd6afd ek3 -- app/src app/tests app/Dockerfile app/docker-compose.yml app/semgrep app/zap app/scripts` пуст).
  Между `7fd6afd` и тегом — только документы (включая `app/README.md`) и свидетельства.
  Итоговые проверки выполнены на `7fd6afd` при чистом дереве (`dirty=false` в каждом
  `run.txt`).
- Образ: `dresstrack-api:local`, собран `docker compose --profile stand build api` из
  [`app/Dockerfile`](../app/Dockerfile) (SDK 10.0.404 и `aspnet:10.0.16-noble-chiseled`,
  оба закреплены по digest). Проверенный образ:
  `sha256:c503307f53cebfb5231cdd71ba7ddc9cf5ed9c87dff6b1770b2b74c3858aaf58`,
  sha256 архива `docker save` — `57b99a05…5697ec`
  ([`candidate/run.txt`](evidence/candidate/run.txt)). Сборка .NET не побайтово
  воспроизводима, поэтому CI собирает образ со своим ID и сканирует именно его
  ([workflow](../.github/workflows/ek3-verification.yml), job `container`).
- Стенд и граница проверки: [`docker-compose.yml`](../app/docker-compose.yml) — PostgreSQL 17
  и API в `Production`, тестовые пользователи (`Seed:Enabled`), ключи и пароли
  генерируются в окружении и в репозиторий не попадают; ZAP только во внутренней сети
  `backend`, пассивный режим, маршруты `/health`, `/auth/login`, `GET /parcels*`
  ([scope](../app/zap/openapi.yaml), [anon](../app/zap/plan-anon.yaml),
  [auth](../app/zap/plan-auth.yaml)).
- Сводный реестр: [FINDINGS.md](FINDINGS.md).
- Решение о выпуске: [RELEASE_DECISION.md](RELEASE_DECISION.md).

## Ключевые цепочки

| ID | Какое свойство подтверждаем, связи с T/SR/D | Фактическое свидетельство для кандидата | Вывод, ограничение или разрыв |
| --- | --- | --- | --- |
| E-01 | T-01, T-02 / SR-01, SR-10 / D-01: чужая посылка неотличима от несуществующей (чтение и изменения), списки — только по привязке, привязка берётся из базы | `ParcelAccessTests`, `ParcelBindingTests` в [`candidate/tests`](evidence/candidate/tests) (74/74); DAST под `buyer1`: своя DT-000001 → 200, чужая DT-000002 → 404 для карточки и истории ([`candidate/dast/auth.md`](evidence/candidate/dast/auth.md), `requestor`); правило Semgrep D-01 с самотестом и убитым мутантом (F-06) | Подтверждено на уровне API и собранного образа. DAST проходил только роль покупателя; операторы и продавцы — тестами |
| E-02 | T-03 / SR-02: действие только своей роли, порядок 404 → 403 → 409 | `ParcelLifecycleTests.ActionOfAnotherRole_IsForbidden_AndChangesNothing`, `NonSeller_CannotCreateParcel`, `OperatorOfParcelPoint_CannotCancelParcel` | Подтверждено |
| E-03 | T-04 / SR-04, SR-05, SR-06 / D-02: серверные поля не принимаются из запроса, изменение после отправки запрещено | `ParcelInputTests` (11 тестов), в т.ч. `UpdateWithServerOwnedFields_IsRejected_AndParcelIsUnchanged`, `ArriveWithClientDeadline_IsRejected_AndServerSetsSevenDays` | Подтверждено |
| E-04 | T-05, T-06 / SR-03, SR-06, SR-07 / D-03: один переход из двух одновременных, просроченную нельзя выдать даже при гонке, история неизменна | `TransitionIntegrityTests` (8 тестов, гонки по 50 повторов, PostgreSQL 17); цепочка F-01: [красный тест](evidence/adv-deadline-guard/before-fix.trx) → fix `84b3b99` → [зелёный](evidence/adv-deadline-guard/after-fix.trx); мутанты M1/M2 | Подтверждено после исправления F-01. Достаточность разобрана в [F-01](FINDINGS.md#анализ-достаточности-почему-зелёный-тест-гонки-не-доказывал-d-03): тест гонки сам по себе срок в SQL не проверяет |
| E-05 | T-07 / SR-11 / D-04: выдача только по коду получателя, лимит 5 попыток (в т.ч. параллельных), код виден только получателю и не хранится | `PickupCodeTests` (7 тестов) | Подтверждено. Код, выманенный у покупателя, — вне границы сервиса (S04) |
| E-06 | T-08 / SR-09 / D-05: блокировка после 5 неудачных входов, одинаковый ответ | `LoginLockoutTests` (3), `HealthAndAuthTests.Login_WrongPasswordAndUnknownLogin_ReturnSameResponse`; DAST anon: `/parcels` без токена → 401 | Подтверждено. Остаток — намеренная блокировка чужой записи (R-01) |
| E-07 | SR-01, SR-11: ответы с кодом получения не кэшируются, `nosniff` | цепочка F-03: ZAP 10021 в [`dast-before`](evidence/dast-before) → fix `549d08a` + `SecurityHeadersTests` ([красный](evidence/headers/before-fix.trx)/[зелёный](evidence/headers/after-fix.trx)) → алерта нет в [`dast-after`](evidence/dast-after) и [`candidate/dast`](evidence/candidate/dast); заголовки контейнера — [`runtime.txt`](evidence/candidate/runtime.txt) | Подтверждено |
| E-08 | Секреты: нет секретов в истории и образе, ключи обязательны вне Development | Gitleaks 8.30.1 — 0 по истории и `app/` ([git](evidence/candidate/gitleaks-git.json), [dir](evidence/candidate/gitleaks-dir.json)); `.env` в `.gitignore`/`.dockerignore`; `SecretKeyFactory` падает без `Jwt:Key`/`PickupCode:Key` в Production | Подтверждено с границей охвата F-09 |
| E-09 | Состав и известные уязвимости зависимостей | SBOM Syft 1.57.2 — 368 компонентов, 27 библиотек ([CycloneDX](evidence/candidate/sbom.cdx.json), [SPDX](evidence/candidate/sbom.spdx.json)); NuGet audit — 0 ([txt](evidence/candidate/nuget-vulnerable.txt)); Trivy fs по lock-файлам — 0 ([json](evidence/candidate/trivy-fs.json)) | SBOM — источник состава, уязвимости оценены отдельно |
| E-10 | Образ: без HIGH/CRITICAL с доступным исправлением, non-root, healthcheck | Trivy 0.77.0 — HIGH 0, MEDIUM 23 без исправления ([txt](evidence/candidate/trivy-image.txt)); цепочка F-04 (база обновлена `a0bd816`); UID 1654, shell отсутствует, healthcheck `healthy` ([`runtime.txt`](evidence/candidate/runtime.txt)) | Остаток F-05 принят (N-01) |
| E-11 | SAST по коду | Semgrep 1.175.0 `p/csharp` + правило D-01 — 0 находок, самотест правила пройден ([json](evidence/candidate/semgrep.json), [test](evidence/candidate/semgrep-rule-test.txt)) | Ограничение F-07: частичный разбор 4 файлов |
| E-12 | Воспроизводимость сборки и проверок | `dotnet restore --locked-mode` (lock-файлы), [`scan.sh`](../app/scripts/scan.sh), [`dast.sh`](../app/scripts/dast.sh), CI [EK3 verification](https://github.com/fkfkya/SO/actions/workflows/ek3-verification.yml) | CI на коде кандидата [49675983469](https://github.com/fkfkya/SO/actions/runs/49675983469) (`5e3d55c`) и на теге [49677324589](https://github.com/fkfkya/SO/actions/runs/49677324589) (`35df61c`): все jobs success (G-10). Повторный `dotnet test` после документов — [`recheck`](evidence/recheck) 74/74 |

## Пробелы и проверка воспроизводимости

- DAST не проходит изменяющие операции (`POST`/`PUT`) и роли продавца/оператора — это
  граница стенда (пассивный режим, без изменения состояния). Эти свойства подтверждены
  интеграционными тестами E-02…E-05; активное сканирование не выполнялось.
- Фоновая задача проверена вызовом `StorageExpiry` в тестах (`ExpiryJob_ReturnsOverdueParcel_AsService`),
  а не по таймеру `StorageExpiryWorker` — таймер в тестах отключён.
- Т-10 (массовое создание посылок) — без проверки, принятый риск R-03.
- Как повторить ключевые проверки — [`app/README.md`](../app/README.md#проверки-безопасности):
  `dotnet test` (ожидается 74/74), `scripts/scan.sh <dir>` (ожидается `HIGH: 0`, 0 находок
  Gitleaks/Semgrep, самотест правила пройден), `scripts/dast.sh <dir>` (оба плана
  «Automation plan succeeded!», в отчётах только 10111).
- Что изменит вывод: любое изменение `app/`, нового digest базового образа или новой БД
  Trivy с `fixed` для CVE из F-05 — повторить `scan.sh`, `dast.sh` и тесты и обновить
  `candidate/`.
