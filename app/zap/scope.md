# Область DAST (DressTrack)

**Единственный объект:** контейнер `api` текущего Compose-проекта, внутренний адрес
`http://api:8080`. С хоста — только `http://127.0.0.1:5080`. Внешние домены и чужие
стенды не сканируются.

**Сеть:** профиль `scan`, сеть `backend` с `internal: true`. ZAP не имеет выхода в
интернет и не видит порт хоста.

**Режим:** пассивный анализ + `openapi` + `requestor`. Активное сканирование, перебор
паролей и изменение состояния (выдача, возврат, создание посылок) не выполняются.

**Маршруты:**

| Метод | Путь | Анонимный проход | Аутентифицированный (`buyer1`) |
| --- | --- | --- | --- |
| GET | `/health` | 200 | — |
| POST | `/auth/login` | 401 на заведомо неверную пару | — |
| GET | `/parcels` | 401 | 200 |
| GET | `/parcels/{own}` | 401 | 200 |
| GET | `/parcels/{own}/history` | — | 200 |
| GET | `/parcels/{foreign}` | 401 | 404 |
| GET | `/parcels/{foreign}/history` | — | 404 |

Планы: [`plan-anon.yaml`](plan-anon.yaml), [`plan-auth.yaml`](plan-auth.yaml).
Контракт OpenAPI: [`openapi.yaml`](openapi.yaml). Запуск: `bash scripts/dast.sh <dir>`.
Аутентификация подтверждается ответами `requestor` (не наличием заголовка в YAML);
расхождение кода ответа валит план (`failOnWarning: true`).
