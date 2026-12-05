# Integration API v1

Обмен с внешними учётными системами (например, 1С). Реализация — `backend/src/FaizaDistribution.Api/Controllers/IntegrationEndpoints.cs`, тесты — `tests/v101.mjs` (раздел Integration).

Базовый адрес: `/api/integration/v1`. Версия контракта — `1.1` (V10.1.1: добавлен журнал событий `GET /events`, изменения обратно совместимы). Несовместимые изменения выпускаются как `/api/integration/v2`, а v1 продолжает работать.

## Авторизация

Внешняя система работает от **служебной учётной записи**: отдельного пользователя с ролью `accountant` (а для чтения журнала — `auditor`). Ему назначают кассы только тех филиалов, с которыми идёт обмен.

1. `POST /api/auth/login` с логином и паролем служебного пользователя. При обязательной 2FA передаётся ещё и `code`.
2. Полученный `accessToken` передаётся в заголовке `Authorization: Bearer <token>`.
3. Каждый запрос должен содержать заголовок `X-Faiza-Request: 1` (защита от CSRF).
4. Токен короткоживущий. Обновление — `POST /api/auth/refresh` с cookie сеанса или повторный вход.

| Кто | contract | counterparties, settlements | events, payments | exchanges |
|---|---|---|---|---|
| accountant, admin | ✓ | ✓ | ✓ | ✓ (своих филиалов) |
| auditor | ✓ | — | ✓ | ✓ (своих филиалов) |
| cashier, manager, ERP-роли, анонимный | — (401/403) | — | — | — |

При `Security:SeparateAdminDuties=true` администратор без финансовой роли не может вызывать `POST /settlements` (403 `separation_of_duties`).

Ограничение частоты — политика `integration`: 120 запросов в минуту с одного адреса (меняется параметром `RateLimits:integration`). При превышении сервер отвечает 429.

## Деньги, даты, ошибки

- Суммы — строки с двумя знаками: `"150.00"`. Валюта — валюта организации (TJS).
- Даты — `yyyy-MM-dd` по часовому поясу Asia/Dushanbe.
- Ошибки возвращаются в формате RFC 7807 (`application/problem+json`): поле `detail` содержит текст по-русски, поле `code` — машинный код там, где он есть.

| Код | Когда |
|---|---|
| 200 | Повтор уже применённого документа (`replayed: true`) или чтение |
| 201 | Документ применён впервые |
| 400 | Неверные данные (код системы, внешний идентификатор, сумма, направление) |
| 401 | Нет токена или сеанс отозван |
| 403 | Роль не допускает действие или указан чужой филиал |
| 409 | `integration_conflict` — тот же внешний идентификатор пришёл с другими данными; также конфликт параллельной транзакции (запрос можно повторить) |
| 422 | `integration_missing_counterparty` — контрагент с таким внешним идентификатором ещё не передан |
| 429 | Превышено ограничение частоты |

## Идемпотентность

Ключ документа — тройка `(system, entityType, externalId)`:

- `system` — код внешней системы: латиница, цифры, `-`, `_`, до 30 символов (`erp1`, `1c-main`);
- `externalId` — идентификатор документа во внешней системе, от 1 до 100 символов.

Повтор с теми же данными возвращает **тот же объект** (200, `replayed: true`). Повтор с другими данными возвращает 409 `integration_conflict`, и объект не меняется. Каждая попытка увеличивает счётчик `attempts` в журнале обмена и пишется в журнал аудита. Запросы выполняются в транзакции Serializable, поэтому параллельные отправки одного документа создают ровно один объект (проверено тестом).

Безопасная стратегия клиента: при сетевой ошибке, 409 без `integration_conflict` или 5xx повторить запрос с теми же данными.

## Маршруты

### GET /contract

Описание контракта.

```json
{"version":"1.1","authentication":"Bearer JWT служебной учётной записи …","idempotency":"(system, entityType, externalId): …",
 "money":"Суммы — строки с двумя знаками …","cursor":"GET /events?after=<cursor> …","deprecated":["GET /payments …"],
 "endpoints":["POST /counterparties","POST /settlements","GET /events?after=&limit=","GET /payments?since=&from=&limit=","GET /exchanges"]}
```

### POST /counterparties

Создаёт контрагента.

```json
{"system":"erp1","externalId":"C-1","name":"ООО «Пример»","kind":"client","taxCode":"123456789"}
```

`kind`: `client`, `supplier`, `employee` или `other`. Ответ (201 или 200 при повторе):

```json
{"exchangeId":1,"entityType":"counterparty","entityId":17,"externalId":"C-1","replayed":false}
```

### POST /settlements

Создаёт задолженность через `ISettlementService` — тот же путь, что у задолженностей, созданных в интерфейсе.

```json
{"system":"erp1","externalId":"S-1","counterpartyExternalId":"C-1","direction":"receivable",
 "basisType":"invoice","basisReference":"INV-1","totalAmount":"150.00","dueDate":"2026-12-20","branchId":1}
```

`direction`: `receivable` (нам должны) или `payable` (мы должны). `branchId` должен быть филиалом служебного пользователя, иначе 403. `null` — задолженность всей организации (разрешено только пользователю без ограничения филиалами).

### GET /events?after=&limit= — рекомендуемая выгрузка проведённых документов

Журнал событий проведения (transactional outbox). Событие создаёт триггер базы данных в **той же транзакции**, что и проведение документа, при любом пути проведения кассового документа: ПКО/РКО, сторно, межкассовый перевод, кассовая сторона банковских и казначейских операций. Если проведение откатилось, события нет. Записи банковских счетов (`BankTransactions`) в журнал не входят, как и в `/payments`.

Номер `sequence` присваивается событию только **после фиксации** транзакции проведения, под эксклюзивной блокировкой публикатора. Поэтому документ, проведённый позже, всегда получает больший номер, даже если его `id` меньше. Клиент, сохранивший курсор, не пропускает поздно проведённые черновики, и параллельные транзакции, зафиксированные в другом порядке, тоже не теряются.

| Параметр | Значение |
|---|---|
| `after` | курсор: последний обработанный `cursor` из предыдущего ответа (в начале — `0`) |
| `limit` | от 1 до 1000, по умолчанию 200 |

```json
{"version":"1.1","items":[{"eventId":"5d0c…","sequence":57,"version":1,"type":"payment.posted","createdAt":"…","publishedAt":"…",
 "payment":{"id":41,"documentNumber":"ПКО-…","date":"2026-12-05","type":"income","amount":"3.00","cashboxId":1,"counterpartyId":null,
 "categoryId":4,"isReversal":false,"reversalOfId":null,"transferId":null,"postedAt":"2026-12-05T11:24:37Z"}}],
 "cursor":57,"hasMore":false}
```

- `type`: `payment.posted` или `payment.reversed`. Сторно — отдельное событие, исходное событие не меняется.
- `eventId` уникален: по нему потребитель отбрасывает дубликаты, если сохранил данные, но не успел сохранить курсор.
- Чужие кассы в ответ не попадают, но `cursor` продвигается и через них. Поэтому служебный пользователь каждого филиала читает журнал своим курсором без пропусков.
- Несколько внешних потребителей независимы: каждый хранит свой курсор, сервер состояние доставки не ведёт.
- Повтор запроса с тем же `after` возвращает те же события. Потеря ответа или перезапуск API ничего не теряют: события хранятся в таблице `IntegrationEvents`, неизменяемой на уровне триггеров.

### GET /payments?since=&from=&limit= — устарело

> **Устарело с V10.1.1.** Курсор `since` — это `id` документа. Черновик с меньшим `id`, проведённый после документа с большим `id`, этим маршрутом **пропускается**. Поведение не менялось, чтобы не сломать существующих клиентов. Ответ содержит заголовки `Deprecation: true` и `Link: </api/integration/v1/events>; rel="successor-version"`. Новые интеграции используют `GET /events`.

Выгружает **проведённые** кассовые документы касс, доступных служебному пользователю.

| Параметр | Значение |
|---|---|
| `since` | курсор: вернуть документы с `id > since` |
| `from` | вернуть документы с датой не раньше `from` |
| `limit` | от 1 до 1000, по умолчанию 200 |

```json
{"version":"1.0","items":[{"id":41,"documentNumber":"ПКО-000041","date":"2026-12-05","type":"income","amount":"3.00",
 "cashboxId":1,"counterpartyId":null,"categoryId":4,"isReversal":false,"reversalOfId":null,"transferId":null,"postedAt":"2026-12-05T11:24:37Z"}],
 "next":41}
```

`next` — значение `since` для следующей страницы. `null` означает, что страниц больше нет. Повтор запроса с тем же `since` безопасен. Сторно приходят отдельными документами с `isReversal: true`, исходный документ не меняется.

### GET /exchanges?system=&page=&pageSize=

Журнал обмена с пагинацией (`pageSize` ≤ 100): `externalId`, `entityId`, `status`, `error`, `attempts`, `createdAt`, `updatedAt`.

Область видимости (D-103): администратор видит весь журнал. Остальные видят записи справочника контрагентов (глобальный справочник, решение D-018) и записи задолженностей только своих филиалов и общих для организации (`branchId = null`). Задолженности других филиалов, их внешние идентификаторы и ошибки обмена не показываются.

## Пример интеграции (Node.js)

```js
const base = 'https://faiza.example/api';
const headers = token => ({'Content-Type': 'application/json', 'X-Faiza-Request': '1', Authorization: 'Bearer ' + token});

async function send(token, path, body) {
  for (let attempt = 1; attempt <= 3; attempt++) {
    const r = await fetch(base + '/integration/v1' + path, {method: 'POST', headers: headers(token), body: JSON.stringify(body)});
    if (r.status === 200 || r.status === 201) return r.json();
    const problem = await r.json().catch(() => ({}));
    if (r.status === 409 && problem.code === 'integration_conflict') throw new Error('Данные документа изменились: ' + body.externalId);
    if (r.status >= 500 || r.status === 409 || r.status === 429) { await new Promise(s => setTimeout(s, attempt * 1000)); continue; }
    throw new Error(`${r.status}: ${problem.detail}`);
  }
  throw new Error('Документ не отправлен: ' + body.externalId);
}

// Курсор хранится у потребителя: сначала сохранить события (идемпотентно по eventId), затем курсор.
async function pullEvents(token, cursor, save) {
  for (;;) {
    const page = await (await fetch(`${base}/integration/v1/events?after=${cursor}&limit=500`, {headers: headers(token)})).json();
    await save(page.items, page.cursor);
    cursor = page.cursor;
    if (!page.hasMore) return cursor;
  }
}
```

## Безопасность

- Служебная учётная запись получает минимум прав: роль `accountant` и кассы только нужных филиалов. Для выгрузки без записи достаточно роли `auditor`.
- Секреты (пароль, 2FA) хранятся во внешней системе, а не в репозитории.
- Сервер не выполняет произвольные запросы: каждый маршрут фиксирован, суммы проверяет `Money.IsValid`, строки — по длине и символам.
- Все обмены фиксируются в `IntegrationExchanges` и журнале аудита (`integration_applied`, `integration_replayed`, `integration_conflict`).
