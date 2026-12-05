# Faiza Cash V8.1 — контракт API (backend ↔ frontend)

Версия контракта: 8.1.0 от 04.12.2026. Владелец: backend-агент (claude-a3). Frontend-агент контракт только читает; изменения согласуются сообщением.

Все маршруты начинаются с `/api`, кроме `/health*`. Существующие маршруты V8.0 сохранены. Изменения V8.1 добавляют новые поля, кроме случаев, явно помеченных «⚠ изменение».

## 1. Общие правила

| Правило | Значение |
|---|---|
| Аутентификация | `Authorization: Bearer <accessToken>` (JWT, 15 минут). Refresh-токен хранится в cookie `faiza_refresh` (HttpOnly, SameSite=Strict, Path=/api/auth) |
| CSRF | Каждый не-GET запрос к `/api/auth/*` с cookie обязан нести заголовок `X-Faiza-Request: 1`. Чужой `Origin` → 403 |
| Язык | `X-Faiza-Language: tg` переключает PDF/CSV/журнал на таджикский |
| Фоновый опрос | **Новое.** Запросы, которые клиент шлёт без действия пользователя (уведомления, счётчики, автообновление), должны нести `X-Faiza-Background: 1`. Такие запросы не продлевают активность сеанса |
| Деньги | `decimal` передаётся строкой с двумя знаками: `"1500.00"`. Принимается строка или число |
| Даты | `DateOnly` — `"2026-12-04"`, бизнес-день Душанбе. Моменты времени — ISO 8601 UTC (`"2026-12-04T06:15:00Z"`) или со смещением. Показывать в `Asia/Dushanbe` (UTC+5) |
| Идемпотентность | Создание операций, переводов, долгов и расписок несёт `requestKey` (UUID). Повтор с тем же телом возвращает сохранённый объект, с другим телом — 409 |
| Пагинация | `?page=1&pageSize=25` (не больше 100) → `{page, pageSize, total, items}` |

### Формат ошибок (RFC 7807 ProblemDetails)

```json
{ "type": "...", "title": "...", "status": 409, "detail": "Текст для пользователя на русском", "code": "approval_not_pending" }
```

`detail` можно показывать пользователю через `t(p.detail)`. Ветвление логики интерфейса — только по `status` и `code`.

| status | code | Когда | Что делает интерфейс |
|---|---|---|---|
| 401 | `session_revoked` | Сеанс отозван, истёк, повтор refresh-токена, сотрудник заблокирован | Очистить состояние, экран входа |
| 401 | `two_factor_required` | Пароль верный, нужен код | Показать поле кода |
| 401 | `two_factor_invalid` | Неверный или уже использованный код | Ошибка в поле кода |
| 401 | (нет code) | Неверный логин или пароль | Общее сообщение, без подсказок |
| 403 | `password_change_required` | Первый вход | Экран смены пароля |
| 403 | `two_factor_setup_required` | Роль требует 2FA, она не подключена | Мастер подключения 2FA |
| 403 | `separation_of_duties` | Администратор без финансовой роли пытается изменить финансовые данные | Скрыть кнопки финансовых действий у чистого администратора |
| 403 | `self_approval` | Согласование своего документа или своей смены | Сообщение |
| 403 | — | Нет прав или нет доступа к кассе | Сообщение |
| 409 | `approval_not_pending` | Решение уже принято | Обновить документ |
| 409 | `open_shift` | Архивирование кассы с открытой сменой | Сообщение |
| 409 | `opening_mismatch`, `closing_mismatch` | Сверка смены (поля `expected`, `difference`) | См. V8.0 |
| 410 | `use_reset_link` | Устаревший сброс пароля администратором отключён | Использовать `password-reset-link` |
| 423 | `session_locked` | Рабочее место заблокировано | Экран разблокировки |
| 429 | `login_locked` | Временная блокировка входа (5 неудач с адреса или 10 с любых адресов за 15 мин) | Сообщение «повторите позже» |
| 400 | `token_invalid` / `token_expired` | Ссылка сброса пароля | Разные тексты, кнопка «запросить новую» |
| 400 | `identity_confirmation_required` | Админ не подтвердил действие своим паролем | Ошибка в поле пароля |
| 400 | `unlock_invalid` | Неверный пароль при разблокировке | Ошибка в поле |
| 503 | `mail_not_configured` | Восстановление по почте не настроено | «Обратитесь к администратору» |

## 2. Вход, сеанс, 2FA

### 2.1 Вход

`POST /api/auth/login` (анонимно, лимит частоты)

```json
{ "login": "kassir1 | kassir1@faiza.tj", "password": "...", "code": "123456 | ABCD-EFGH-IJKL-MNOP" }
```

`login` — логин **или рабочая почта**. `code` — шесть цифр из приложения или резервный код. Ответ 200 (и для `refresh`, `change-password`, `2fa/enable`, `2fa/disable`):

```json
{
  "accessToken": "eyJ...", "expiresIn": 900,
  "user": { "id": "uuid", "login": "kassir1", "fullName": "...", "active": true, "mustChangePassword": false,
            "roles": ["cashier"], "twoFactorEnabled": true, "email": "kassir1@faiza.tj", "employeeCode": "EMP-000007" },
  "twoFactorSetupRequired": false,
  "session": { "id": "uuid", "locked": false, "idleLockSeconds": 180, "absoluteExpiresAt": "2026-12-04T18:00:00+00:00" }
}
```

Сценарий входа:

```
login(login,password) ─► 401 two_factor_required ─► login(+code) ─► 200
                      └► 200 + mustChangePassword ─► change-password ─► 200 + twoFactorSetupRequired ─► мастер 2FA
                      └► 200 + twoFactorSetupRequired=true ─► мастер 2FA (ограниченный сеанс: доступны только /api/auth/* и /api/time)
```

### 2.2 Мастер подключения 2FA

| Шаг | Запрос | Ответ |
|---|---|---|
| Состояние | `GET /api/auth/2fa` | `{enabled, recoveryCodesLeft, pendingSetup, required}` |
| Секрет | `POST /api/auth/2fa/setup` `{password}` | `{secret, uri, issuer, account, digits:6, period:30, algorithm:"SHA1"}`. QR-код строится на клиенте из `uri` (otpauth://), `secret` показывается для ручного ввода. Совместимо с Google Authenticator, Microsoft Authenticator, Aegis |
| Подтверждение | `POST /api/auth/2fa/enable` `{code}` | `{session:<как login>, recoveryCodes:["ABCD-EFGH-IJKL-MNOP", …8]}`. Коды показываются **один раз**. Все прежние сеансы завершаются, используется новый `session.accessToken` |
| Новые резервные коды | `POST /api/auth/2fa/recovery-codes` `{password, code}` | `{recoveryCodes}` |
| Отключение / смена телефона | `POST /api/auth/2fa/disable` `{password, code}` | `{session}`. Если 2FA обязательна, сразу последует `two_factor_setup_required` |
| Сброс администратором | `POST /api/users/{id}/two-factor-reset` `{password:<пароль администратора>, reason}` ⚠ изменение: тело обязательно | 204. Сеансы сотрудника завершаются |

Повторное использование TOTP-кода запрещено (последний принятый шаг запоминается). Пять неверных кодов за 15 минут → 429.

### 2.3 Сеанс и блокировка рабочего места

| Запрос | Назначение |
|---|---|
| `GET /api/auth/session` | `{id, locked, lockedAt, idleLockSeconds, lastActivityAt, absoluteExpiresAt, serverTimeUtc}` |
| `POST /api/auth/session/activity` | Отметка активности пользователя (клавиатура или мышь), не чаще раза в 30–60 с. 204 |
| `POST /api/auth/lock` | Ручная блокировка. 204 |
| `POST /api/auth/unlock` `{password}` | 204. Неверный пароль → 400 `unlock_invalid`. Пятая ошибка завершает сеанс → 401 `session_revoked` |
| `GET /api/auth/sessions` | Мои активные сеансы: `[{id, current, createdAt, lastActivityAt, absoluteExpiresAt, locked, ipAddress, userAgent}]` |
| `DELETE /api/auth/sessions/{id}` | Завершить свой сеанс. 204 |
| `POST /api/auth/sessions/revoke-others` | Завершить все, кроме текущего. `{revoked}` |
| `GET /api/auth/login-history?limit=30` | `[{id, action, result, timestampUtc, ipAddress, userAgent}]`, где `action` ∈ login, login_failed, logout, login_new_device, session_locked, … |
| `POST /api/auth/logout` | Завершает сеанс на сервере. 204 |

Правила для интерфейса:

1. Таймер простоя по `session.idleLockSeconds` (по умолчанию 180). По истечении — экран блокировки и `POST /auth/lock`.
2. Сервер блокирует сеанс сам, если с последней активности прошло больше интервала. Любой запрос, кроме `GET /auth/session`, `/auth/unlock`, `/auth/logout`, `/auth/me` и `/time`, получит **423 `session_locked`**.
3. Состояние между вкладками синхронизируется через `BroadcastChannel('faiza-session')` или событие `storage`: сообщения `locked`, `unlocked`, `logout`. Это зона frontend; сервер — источник истины, проверяется через `GET /auth/session`.
4. Открытая кассовая смена при блокировке сохраняется.
5. Абсолютный срок сеанса — `absoluteExpiresAt` (по умолчанию 12 ч). После него refresh возвращает 401 `session_revoked`.

### 2.4 Восстановление пароля

| Запрос | Ответ |
|---|---|
| `POST /api/auth/forgot-password` `{email}` | 204 **одинаково** для существующего и несуществующего адреса. 400 — неверный формат адреса, 503 `mail_not_configured` |
| `POST /api/auth/reset-password/check` `{token}` | 204 или 400 `token_invalid` / `token_expired`. Вызывать при открытии `/#/reset-password?token=…` |
| `POST /api/auth/reset-password` `{token, newPassword}` | 204. Ссылка одноразовая, все сеансы завершаются. Вход после сброса по-прежнему требует 2FA |
| `POST /api/users/{id}/password-reset-link` `{password:<пароль администратора>, reason}` (admin) | `{delivery:"email", expiresAt}` или `{delivery:"manual", token, link, expiresAt}`. Ссылка действует 24 ч. Администратор пароль не видит и не задаёт |
| `POST /api/users/{id}/password-reset` ⚠ устаревший | В рабочей среде 410 `use_reset_link` (`Security:AllowAdminPasswordSet=false`) |

Пароль: от 10 до 256 символов, буквы и цифры, должен отличаться от текущего.

## 3. Серверное время

`GET /api/time` (анонимно)

```json
{ "utc": "2026-12-04T06:15:03.123+00:00", "timeZone": "Asia/Dushanbe", "offsetMinutes": 300, "local": "2026-12-04T11:15:03+05:00", "today": "2026-12-04" }
```

Часы в интерфейсе считаются как `serverUtc + (Date.now() - receivedAt)` с поправкой раз в 5–10 минут. Дату документа по умолчанию брать из `today`.

## 4. Сотрудники, кассы, настройки

| Изменение | Описание |
|---|---|
| `POST /api/users` | Новое поле `email` (необязательное, уникальное, используется для входа и восстановления). Ответ содержит `employeeCode` (`EMP-000001`) |
| `PATCH /api/users/{id}` | Новые поля `email`, `clearEmail`. Блокировка или смена ролей сразу завершает сеансы сотрудника |
| `GET /api/users/{id}/sessions`, `DELETE /api/users/{id}/sessions` (admin) | Сеансы сотрудника, отзыв всех |
| `POST /api/cashboxes` | `code` необязателен: без него генерируется `CASH-<код филиала>-001`. Новое поле `responsibleUserId` |
| `PATCH /api/cashboxes/{id}` | Новые поля `responsibleUserId`, `clearResponsible`. `active:false` при открытой смене → 409 `open_shift`. Касса архивируется, не удаляется (`archivedAt`) |
| `GET /api/cashboxes` | Новые поля `responsibleUserId`, `archivedAt` |
| `PUT /api/cashboxes/{id}/opening` | Новое поле `basis` (основание, до 300 символов) |
| `GET /api/settings/security` (admin, auditor) | `{idleLockMinutes, sessionAbsoluteHours, approvalThreshold, requireTwoFactor, separateAdminDuties}` |
| `PUT /api/settings/security` (admin) | `{idleLockMinutes?:1..60, sessionAbsoluteHours?:1..24, approvalThreshold?:"5000.00", clearApprovalThreshold?:true}` |

## 5. Документы и согласование (maker–checker)

Статусы операции: `draft` → (`pending_approval` → `approved` | `rejected`) → `posted`. Движение денег создаёт **только** `posted`.

```
draft ──post──────────────────────────────► posted          (если согласование не требуется)
draft ──submit──► pending_approval ──approve──► approved ──post──► posted
                                   └─reject(reason)──► rejected ──PATCH──► draft
```

Согласование требуется (`requiresApproval: true`), если документ расходный, сумма ≥ `approvalThreshold` организации, это не сторно и не сторона перевода.

| Запрос | Роли | Тело / ответ |
|---|---|---|
| `POST /api/operations/{id}/submit` | автор (cashier) или accountant | `{expectedVersion}` → операция |
| `POST /api/operations/{id}/approve` | accountant, manager с доступом к кассе, **не автор** | `{expectedVersion, reason?}` → операция |
| `POST /api/operations/{id}/reject` | accountant, manager, не автор | `{expectedVersion, reason}` (причина обязательна) → операция |
| `POST /api/operations/{id}/post` | как V8.0 | Для `requiresApproval` разрешено только из `approved`; остаток и лимит проверяются заново |
| `GET /api/approvals?status=pending_approval&cashboxId=&page=` | accountant, manager, auditor — документы своих касс; cashier — свои | `{page,pageSize,total,items:[{operation, canDecide, overdue}]}`. `overdue` — ожидает больше 24 ч |
| `GET /api/operations/{id}/history` | все с доступом к кассе | `{operation, decisions:[{action,actor,reason,amount,timestampUtc}], events:[{action,user,result,reason,timestampUtc}]}` |

Новые поля операции: `requiresApproval, submittedAt, approvedBy, approvedAt, rejectionReason`. Фильтр `GET /api/operations?status=` принимает `pending_approval | approved | rejected`. PATCH и DELETE разрешены для `draft` и `rejected`; документ с историей согласования не удаляется.

## 6. Смены и переводы

| Изменение | Описание |
|---|---|
| Смена | Новые поля `number` (`SHF-2026-000001`), `differenceStatus` (`none | pending | approved | rejected`), `differenceReviewedBy`, `differenceReviewedAt`, `differenceReviewNote` |
| Закрытие с расхождением | Требует `note`, `differenceStatus = pending`. Остаток не корректируется автоматически |
| `POST /api/shifts/{id}/difference-review` | accountant, manager, **не закрывший смену**: `{decision:"approve"|"reject", note}` → смена |
| Перевод | Новое поле `number` (`TRF-2026-000001`) |

## 7. Журнал аудита и безопасность

| Запрос | Роли | Описание |
|---|---|---|
| `GET /api/audit` | admin, accountant, manager, auditor | Новые фильтры: `cashboxId, branchId, result (success/denied/failed), entityId`. Новые поля элемента: `eventId, timestampUtc, userRole, branchId, cashboxId, shiftId, reason, result, sessionId, correlationId`; `ipAddress`, `userAgent` — только admin и auditor |
| `GET /api/audit/export.csv?from=&to=&action=&userId=&cashboxId=` | admin, auditor | CSV (UTF-8 BOM, `;`), не больше 10 000 строк (иначе 413) |
| `GET /api/audit/integrity` | admin, auditor | `{valid, checkedLinks, brokenAtSeq, brokenEventId, problem, unsealedOlderThanFiveMinutes, lastHash, lastSeq}` |
| `GET /api/security/overview` | admin, auditor | `{activeSessions, lockedSessions, lockedLogins, usersWithoutTwoFactor:[{id,fullName,employeeCode}], failedLoginsLast24h, deniedLast24h, recent:[…]}` |
| `GET /api/system/health` | admin | `{database:{ok,latencyMs,pendingMigrations}, mail:{configured,lastSentAt,lastFailureAt}, backups, audit:{unsealedEvents}, unclosedShiftsFromPreviousDays, serverTimeUtc}` |
| `GET /health/live`, `GET /health/ready` | анонимно | Liveness и readiness (база и миграции) |

## 8. Глобальный поиск

`GET /api/search?q=<2..100 символов>&limit=10` (все роли, 60 запросов в минуту)

```json
{ "query": "РКО", "operations": [{"id":1,"documentNumber":"РКО-…","description":"…","status":"posted","type":"expense","amount":"10.00","date":"2026-12-04","cashboxId":3}],
  "transfers": [], "shifts": [], "cashboxes": [], "counterparties": [], "users": [] }
```

Операции, переводы, смены и кассы — только из назначенных касс. `users` заполняется только для администратора. Отдельной пагинации нет: `limit` на группу, для полного списка — переход в раздел с фильтром.

## 9. Ролевые агрегаты для панели

Используются существующие `GET /api/dashboard?cashboxId=`, `GET /api/notifications`, `GET /api/summary`. Новое:

- счётчик ожидающих согласований — `GET /api/approvals?status=pending_approval&pageSize=1` → `total`;
- безопасность (admin/auditor) — `GET /api/security/overview`;
- незакрытые смены прошлых дней (admin) — `GET /api/system/health` → `unclosedShiftsFromPreviousDays`.

Опрос этих счётчиков — с заголовком `X-Faiza-Background: 1`.

## 10. Права (кратко)

Полная матрица: [RBAC_MATRIX.md](RBAC_MATRIX.md). При `Security:SeparateAdminDuties=true` (рабочая среда) администратор без роли accountant, cashier или manager получает 403 `separation_of_duties` на POST/PATCH/DELETE `/api/operations*`, `/api/shifts*`, `/api/transfers*`, `/api/settlements*`, `/api/representative-receipts*`, `/api/approvals*`.

## 11. Примеры

```http
POST /api/operations/42/approve
Authorization: Bearer eyJ...
Content-Type: application/json

{"expectedVersion": 2}
```

```http
HTTP/1.1 403 Forbidden
Content-Type: application/problem+json

{"status":403,"detail":"Нельзя согласовать собственный документ.","code":"self_approval"}
```
