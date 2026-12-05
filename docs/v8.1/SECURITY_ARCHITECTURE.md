# Архитектура безопасности Faiza Cash V8.1

## 1. Вход и выдача токенов

```mermaid
sequenceDiagram
  participant U as Сотрудник (браузер)
  participant A as API
  participant D as PostgreSQL
  U->>A: POST /auth/login {login|email, password}
  A->>D: счётчики неудач (адрес+логин ≤5, логин ≤10 за 15 мин)
  A->>D: SELECT … FOR UPDATE пользователя
  A->>A: PBKDF2-SHA512 600k (decoy для неизвестного логина)
  alt 2FA включена и нет кода
    A-->>U: 401 two_factor_required
    U->>A: POST /auth/login {…, code}
    A->>A: TOTP RFC 6238 ±1 шаг, шаг > последнего принятого
  end
  A->>D: INSERT Sessions (абсолютный срок, устройство)
  A->>D: INSERT RefreshTokens (SHA-256 хеш, SessionId)
  A-->>U: accessToken (JWT 15 мин: sub, roles, session_version, sid) + cookie faiza_refresh
```

Если сотруднику нужно сменить пароль или подключить обязательную 2FA, выдаётся **ограниченный сеанс**. `AccessMiddleware` пропускает такой токен только к `/api/auth/*` и `/api/time`; всё остальное получает 403 `password_change_required` или `two_factor_setup_required`.

## 2. Проверка каждого запроса (`AccessMiddleware`)

```
JWT валиден (подпись, issuer, audience, срок)
 └─ пользователь активен и session_version совпадает ............ иначе 401 session_revoked
 └─ роли в токене ⊆ текущие роли в БД ........................... иначе 401
 └─ сеанс sid существует, не отозван, не истёк абсолютный срок .. иначе 401 session_revoked
 └─ сеанс заблокирован (вручную или простой > IdleLockMinutes) .. иначе 423 session_locked
      (допускаются только /auth/session, /auth/unlock, /auth/logout, /auth/me, /time)
 └─ активность обновляется, если нет заголовка X-Faiza-Background (не чаще раза в 15 с)
 └─ смена пароля, обязательная 2FA ............................... иначе 403
 └─ разделение обязанностей администратора (SeparateAdminDuties) .. иначе 403 separation_of_duties
 └─ доступ к кассе из cashboxId и маршрута ........................ иначе 403
обработчик: роль ([Authorize(Roles)]) + ICashboxAccess.Require внутри транзакции
```

Любой ответ 403 аутентифицированному пользователю записывается в журнал событием `access_denied` отдельной транзакцией (`RequestMiddleware.RecordDenied`), поэтому откат запроса не стирает попытку.

## 3. Сеансы и блокировка рабочего места

| Свойство | Реализация |
|---|---|
| Простой | `Organization.IdleLockMinutes`, по умолчанию 3, диапазон 1–60. Сервер сравнивает `now − LastActivityAt` |
| Ручная блокировка | `POST /auth/lock` → `Sessions.LockedAt` |
| Разблокировка | `POST /auth/unlock {password}`; пятая ошибка отзывает сеанс |
| Фоновый опрос | Заголовок `X-Faiza-Background: 1` не продлевает активность |
| Абсолютный срок | `Organization.SessionAbsoluteHours`, по умолчанию 12 ч; refresh-токен не живёт дольше сеанса |
| Отзыв | Свой сеанс, все кроме текущего, все сеансы сотрудника администратором; автоматически при смене пароля, ролей, блокировке, включении и сбросе 2FA, повторе refresh-токена |
| Новое устройство | Отпечаток `SHA-256(User-Agent)`; первый вход с нового отпечатка пишет `login_new_device` |
| Смена | Открытая кассовая смена при блокировке не закрывается |

## 4. Двухфакторная аутентификация

```mermaid
stateDiagram-v2
  [*] --> НеПодключена
  НеПодключена --> Настройка: setup {password} → secret + otpauth URI
  Настройка --> Включена: enable {code} → 8 резервных кодов, все сеансы отозваны
  Включена --> Включена: recovery-codes {password, code}
  Включена --> НеПодключена: disable {password, code}
  Включена --> НеПодключена: сброс администратором {пароль админа, основание}
```

| Мера | Реализация |
|---|---|
| Алгоритм | RFC 6238: HMAC-SHA1, 30 с, 6 цифр, окно ±1 шаг. Совместим с Google и Microsoft Authenticator, Aegis |
| Хранение секрета | ASP.NET Data Protection (`FaizaCash.TwoFactorSecret.v1`), ключи в постоянном каталоге |
| Повтор кода | `TotpLastStep`: код с шагом не новее последнего принятого отвергается |
| Резервные коды | 8 × 80 бит, хранятся SHA-256, одноразовые |
| Перебор | 5 неверных кодов за 15 минут → 429 (счётчик по сотруднику, не по адресу) |
| Обход через восстановление | Сброс пароля не снимает 2FA: после него вход требует код |
| Аудит | `two_factor_setup_started`, `_enabled`, `_disabled`, `_reset`, `_reset_denied`, `_failed`, `_recovery_codes_regenerated` |

## 5. Восстановление пароля

Токен — это строка `userId | SHA-256(хеш пароля) | срок`, защищённая Data Protection (`FaizaCash.EmailPasswordRecovery.v2`). В базе токен не хранится. Одноразовость обеспечивает отпечаток хеша пароля: после смены пароля он не совпадает. Почтовый запрос ставится в очередь до поиска сотрудника, поэтому ответ и время ответа не зависят от существования адреса. В Production SMTP работает только через TLS.

| Сценарий | Срок | Ограничения |
|---|---|---|
| По рабочей почте | 15 минут | Лимит частоты, одинаковый ответ, повтор адреса не чаще раза в 2 минуты |
| Через администратора | 24 часа | Пароль администратора и основание; ссылка уходит на почту сотрудника или выдаётся администратору для передачи лично. Пароль администратор не видит |

Ограничение: при выдаче ссылки вручную администратор технически может воспользоваться ею сам. Это фиксируется в журнале (`user_password_reset_link`, основание), а вход всё равно требует второй фактор сотрудника.

## 6. Журнал аудита

| Поле ТЗ | Столбец `AuditEvents` |
|---|---|
| EventId | `Id` |
| UserId, UserRole | `UserId`, `UserRole` |
| Action, EntityType, EntityId | `Action`, `Entity`, `EntityId` |
| OldValues, NewValues | `Details.changes.{поле}.before/after` (без паролей, токенов и почты) |
| TimestampUtc | `CreatedAt` (timestamptz, серверное время) |
| IpAddress, UserAgent, SessionId, CorrelationId | Заполняются из запроса (`CurrentActor.For`) |
| BranchId, CashRegisterId, ShiftId | `BranchId`, `CashboxId`, `ShiftId` |
| Reason, Result | `Reason`, `Result` (`success`, `denied`, `failed`) |

Финансовое изменение и его событие записываются в одной транзакции: если событие не записалось, проведение откатывается (проверено тестом V8.0).

### Защита от изменения

```
AuditEvents ──(триггер audit_immutable: UPDATE/DELETE запрещены; audit_truncate_forbidden)──►
     │ фоновое запечатывание раз в 30 с (advisory lock)
     ▼
AuditSeals(Seq, EventId, PrevHash, Hash)   Hash = SHA-256(PrevHash + "\n" + канон(события))
     (триггер append-only, запрет TRUNCATE; FK на событие)
```

| Уровень | Что защищает | Граница |
|---|---|---|
| Триггеры | Прикладной код и любые SQL-запросы без прав владельца | Владелец таблицы может отключить триггер |
| REVOKE UPDATE, DELETE, TRUNCATE для `faiza_runtime` (`deploy/provision-runtime-role.sql`) | Компрометацию API | Не защищает от владельца (`faiza_migrator`) и суперпользователя |
| Хеш-цепочка, `GET /audit/integrity` | Обнаруживает изменение, удаление и вставку задним числом | Владелец БД может пересчитать всю цепочку. Обнаружить это можно, только сравнив с внешней контрольной точкой: выгрузить `lastHash`/`lastSeq` и хранить вне сервера (печать, отдельный носитель) |

Абсолютная неизменяемость не заявляется: система обнаруживает изменения, а не делает их невозможными для администратора сервера БД.

## 7. Разделение обязанностей и maker–checker

- Администратор управляет системой; финансовые изменения в рабочей среде ему запрещены, если не назначена финансовая роль.
- Расход на сумму не ниже порога требует решения другого сотрудника (бухгалтер или руководитель с доступом к кассе). Самосогласование запрещено кодом и ограничением `CK_Operations_Approval` (`ApprovedBy <> CreatedBy`).
- Согласование не меняет остаток; проведение заново проверяет порог, остаток, лимит и открытую смену в Serializable-транзакции.
- Расхождение смены рассматривает не тот, кто закрыл смену.

```mermaid
flowchart LR
  D[draft] -- post, сумма < порога --> P[posted]
  D -- submit --> W[pending_approval]
  W -- approve, не автор --> A[approved]
  W -- reject + причина --> R[rejected]
  R -- PATCH --> D
  A -- post: остаток, лимит, смена --> P
```

## 8. Прочие меры (V8.0, сохранены)

CSRF: SameSite=Strict, заголовок `X-Faiza-Request`, проверка `Origin`. CORS только для настроенных адресов. CSP без внешних адресов. Параметризованные запросы EF Core. CSV-ячейки экранируются от формул. Пароли, коды, токены и секреты в журнал и логи не попадают: в журнале почта маскируется (`***`), у SMTP-ошибок пишется только тип исключения.

## 9. Конфигурация рабочей среды

`appsettings.Production.json`: `Security:RequireTwoFactor=true`, `Security:SeparateAdminDuties=true`, `Security:AllowAdminPasswordSet=false`, `RefreshCookie:Secure=true`. Production не стартует без `KnownProxies`, с незащищённой cookie или с неприменёнными миграциями.
