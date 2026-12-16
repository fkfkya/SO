# DressTrack — кандидат на выпуск EK3

Веб-API DressTrack: посылки магазина одежды от создания до выдачи в пункте и возврата.
Паспорт и концепция безопасности — в [`PROJECT.md`](../PROJECT.md), свидетельства и
решение о выпуске — в [`release/`](../release/RELEASE_DECISION.md).

## Что реализовано

| Точка входа | Роль | Что делает | Решение |
| --- | --- | --- | --- |
| `GET /health` | без входа | сервер и база доступны | — |
| `POST /auth/login` | без входа | JWT на 1 час; одинаковый 401 на неверный пароль, неизвестный логин и блокировку; 5 неудач — блокировка на 15 минут | D-05 |
| `GET /parcels`, `/parcels/{id}`, `/parcels/{id}/history` | все | только посылки своей привязки; чужая = несуществующая (404); ответ по роли | D-01, D-02 |
| `POST /parcels`, `PUT /parcels/{id}` | продавец | создание и изменение только в статусе «Создано» | D-02 |
| `POST /parcels/{id}/ship`, `/cancel`, `/returned` | продавец | отправка, отмена, приём возврата | D-03 |
| `POST /parcels/{id}/arrive` | оператор | прибытие, место хранения; срок = время сервера + 7 дней | D-02, D-03 |
| `POST /parcels/{id}/issue` | оператор | выдача только по 6-значному коду покупателя, не более 5 неверных попыток | D-03, D-04 |
| `POST /parcels/{id}/return` | оператор | возврат с причиной | D-03 |
| фоновая задача | сервис | раз в час переводит просроченные посылки в возврат | D-03 |

Все ответы содержат `Cache-Control: no-store` и `X-Content-Type-Options: nosniff`.

## Окружение

- Docker с Docker Compose v2 (проверялось на Docker Desktop, macOS arm64, и
  `ubuntu-24.04` в GitHub Actions);
- .NET SDK 10.0.404 или новее в полосе 10.0.4xx ([`global.json`](global.json)) — для
  тестов и запуска без контейнера;
- для `scripts/scan.sh`: Trivy 0.77.0, Syft 1.57.2, Gitleaks 8.30.1 (Semgrep запускается в
  контейнере); `curl`, `python3`;
- свободные порты `55432` (база) и `5080` (API).

Все команды ниже выполняются из папки `app`.

## Секреты стенда

```bash
cp .env.example .env
```

Заполните значения в угловых скобках. `Jwt__Key` и `PickupCode__Key` — не менее 32 байт,
например `openssl rand -base64 48`. Файл `.env` в git и в образ не попадает. Вне
Development приложение не запустится без обоих ключей.

## Запуск стенда в контейнере

```bash
docker compose --profile stand build api
docker compose --profile stand up -d --wait api
curl -i http://127.0.0.1:5080/health
```

**Ожидаемый результат:** `HTTP/1.1 200 OK`, тело `Healthy`, заголовки `Cache-Control:
no-store` и `X-Content-Type-Options: nosniff`, заголовка `Server` нет. Контейнер в
`docker compose ps` — `healthy`; API работает в `Production` от UID 1654.

Остановка: `docker compose --profile stand down` (данные базы удаляются с `-v`).

## Запуск без контейнера (разработка)

```bash
docker compose up -d --wait db
set -a && source .env && set +a
dotnet run --project src/DressTrack.Api
```

Окружение Development, адрес `http://localhost:5080`; ключи без `.env` генерируются на
время запуска. Не запускайте одновременно со стендом — порт тот же.

## Тестовые данные и сценарий

| Логин | Роль | Привязка | Видит посылки |
| --- | --- | --- | --- |
| `seller1` | продавец | Магазин 1 | DT-000001, DT-000003 |
| `seller2` | продавец | Магазин 2 | DT-000002 |
| `buyer1` | покупатель | — | DT-000001 |
| `buyer2` | покупатель | — | DT-000002, DT-000003 |
| `operator1` | оператор | Пункт 1 | DT-000001 |
| `operator2` | оператор | Пункт 2 | DT-000002, DT-000003 |

Пароль всех пользователей — `Seed__Password` из `.env`. DT-000001 ожидает выдачи в пункте 1.

```bash
set -a && source .env && set +a
token() { curl -s http://127.0.0.1:5080/auth/login -H "Content-Type: application/json" \
  -d "{\"login\":\"$1\",\"password\":\"$Seed__Password\"}" | python3 -c 'import json,sys;print(json.load(sys.stdin)["token"])'; }
BUYER=$(token buyer1); OPERATOR=$(token operator1)
ID=$(curl -s http://127.0.0.1:5080/parcels -H "Authorization: Bearer $BUYER" \
  | python3 -c 'import json,sys;print(json.load(sys.stdin)[0]["id"])')
CODE=$(curl -s http://127.0.0.1:5080/parcels/$ID -H "Authorization: Bearer $BUYER" \
  | python3 -c 'import json,sys;print(json.load(sys.stdin)["pickupCode"])')
curl -s -o /dev/null -w "%{http_code}\n" -X POST http://127.0.0.1:5080/parcels/$ID/issue \
  -H "Authorization: Bearer $OPERATOR" -H "Content-Type: application/json" -d '{"code":"000000"}'
curl -s -o /dev/null -w "%{http_code}\n" -X POST http://127.0.0.1:5080/parcels/$ID/issue \
  -H "Authorization: Bearer $OPERATOR" -H "Content-Type: application/json" -d "{\"code\":\"$CODE\"}"
```

**Ожидаемый результат:** `403` на неверный код (если `000000` случайно совпал с кодом —
`200`), затем `200`; в `GET /parcels/$ID/history` последняя запись — `Issued` от
`operator1`. Повторный `issue` — `409`.

## Автоматические тесты

```bash
dotnet test
```

Нужен запущенный Docker: тесты поднимают отдельный PostgreSQL через Testcontainers.
**Ожидаемый результат:** `пройдено 74, не пройдено 0`. Ключевые наборы: `ParcelAccessTests`,
`ParcelBindingTests` (D-01), `ParcelInputTests` (D-02), `TransitionIntegrityTests` (D-03,
гонки по 50 повторов), `PickupCodeTests` (D-04), `LoginLockoutTests` (D-05),
`SecurityHeadersTests`. Один тест: `dotnet test --filter "FullyQualifiedName~IssueDecidedBeforeDeadline"`.

## Проверки безопасности

```bash
bash scripts/scan.sh ../release/evidence/local
bash scripts/dast.sh ../release/evidence/local/dast
```

- `scan.sh` собирает образ и сохраняет: `run.txt` (commit, ID образа), SBOM CycloneDX и
  SPDX (Syft), Trivy по образу и lock-файлам, NuGet audit, Gitleaks по истории и `app/`,
  самотест правила и скан Semgrep. Завершается ошибкой при HIGH/CRITICAL в образе.
  **Ожидаемо:** `HIGH: 0, CRITICAL: 0` в `trivy-image.txt`; пустые `gitleaks-*.json`
  (`[]`); `1/1: ✓ All tests passed` в `semgrep-rule-test.txt`; `"results": []` в
  `semgrep.json`.
- `dast.sh` поднимает стенд (образ должен быть собран), получает токен `buyer1` и id
  посылок DT-000001 (своя) и DT-000002 (чужая), запускает ZAP 2.17.1 без токена и с токеном
  во внутренней сети. Область — [`zap/scope.md`](zap/scope.md). **Ожидаемо:** дважды
  `Automation plan succeeded!`; в отчётах `anon.md`/`auth.md` только «Authentication
  Request Identified» (Informational). Любое расхождение кодов ответа `requestor` валит план.
- CI повторяет то же на каждый push:
  [`.github/workflows/ek3-verification.yml`](../.github/workflows/ek3-verification.yml).

Результаты кандидата, на которые опирается решение о выпуске, — в
[`release/evidence/candidate`](../release/evidence/candidate).
