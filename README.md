# Доставка: слоты и курьеры

Учебный проект «Проектная неделя», вариант 03. ASP.NET MVC (.NET 10) + PostgreSQL 17 +
ClosedXML + nginx + Docker Compose + GitHub Actions.

Приложение принимает Excel-файл с заказами, курьерами, слотами доставки и списком
IP-доступа, проверяет строки и конфликты до записи в БД, показывает отчёт об импорте,
разделяет покупательскую (телефон) и диспетчерскую (ВМ/хост) зоны по IP-адресу,
позволяет управлять белым списком IP с TTL и ведёт аудит-журнал всех запросов с фильтром.

- Протокол экспериментов (подмена `X-Forwarded-For`, смена IP телефона, relay):
  [`docs/experiments.md`](docs/experiments.md)
- Материалы и шпаргалка к защите: [`docs/defense.md`](docs/defense.md)
- Демо-файл варианта: [`data/Вариант-03-Доставка.xlsx`](data/Вариант-03-Доставка.xlsx)

## Возможности

| Блок | Что сделано | Где в коде |
|---|---|---|
| Импорт Excel | Листы «Заказы», «Курьеры», «Слоты», «IP-доступ»; валидация форматов, обязательных полей, дублей и ссылок; построчный отчёт по листам и замечаниям; строки с ошибками и конфликтами в БД не загружаются; импорт в одной транзакции | `src/Delivery.Core/Import/`, `Views/Import/` |
| CRUD и сценарии | Диспетчерская: назначение/снятие курьера, перенос заказа в другой слот, загрузка курьеров; покупательская страница «Мои заказы»: состав заказа, окно доставки, статус и имя курьера | `Services/DispatchService.cs`, `Controllers/DispatchController.cs`, `Controllers/MyOrdersController.cs` |
| Конфликты до записи (фишка) | `ConflictService` без БД: пересечение окон курьера (полуинтервалы `[начало, конец)`), зоны заказа/курьера/слота, несуществующие слоты; список конфликтов возвращается до записи; при импорте — отчёт «конфликтов — 2 (строк — 3)» | `Services/ConflictService.cs`, `Services/ScheduleFormat.cs` |
| Роли по IP | `IpAccessMiddleware` определяет роль, отдельный слой `IpAccessFilter` (`[RequireIpRole]`, `[AllowAnonymousIp]`) проверяет права; страница отказа 403; `/Access` — добавление, изменение роли/TTL, удаление IP; TTL привязки | `Security/`, `Services/IpAccessAdminService.cs` |
| Аудит-журнал | Все запросы (кроме статики) пишутся в БД: IP, роль, метод, путь, действие, результат, статус, время, детали; `/Audit` — фильтры по IP, результату, роли, периоду, поиск, пагинация, сводка | `Security/AuditLogMiddleware.cs`, `Controllers/AuditController.cs`, `Views/Audit/` |
| Docker + nginx | 3 сервиса (`db`, `app`, `nginx`); порт приложения не публикуется; `nginx` перезаписывает `X-Forwarded-For`/`X-Real-IP` реальным IP, второй слой — `deny 192.168.4.47` со своей 403-страницей; админский порт только на loopback | `docker-compose.yml`, `docker-compose.relay.yml`, `nginx/default.conf` |
| CI | GitHub Actions на каждый push/PR: сборка Release и 88 тестов, включая 2 интеграционных на PostgreSQL | `.github/workflows/ci.yml` |
| Тесты | 88 тестов: импорт Excel (13), IP-политика и нормализация адресов (27), конфликты и пересечения (11), аудит (34), smoke (1), интеграционные на PostgreSQL (2) | `tests/Delivery.Tests/` |

## Архитектура

```text
  телефон (Windows + Docker Desktop) ──► relay.ps1 :8081 (хост) ── PROXY TCP4 ──┐
  телефон (Linux / Docker Engine) ────► nginx :80 (published 8081) ─────────────┤
  администратор (ВМ / хост) ──────────► 127.0.0.1:8080 ──► nginx :8081 ─────────┤
                                                                                ▼
                                                               nginx (default.conf)
                                                   realip, map, deny 192.168.4.47, XFF
                                                                                │
                                                                                ▼
                                              app:8080 (172.28.0.11, не опубликован)
                                                                                │
                                                                                ▼
                                              db:5432 (postgres:17-alpine, volume pgdata)
```

- Сеть compose `delivery_net` — `172.28.0.0/24`: nginx `172.28.0.10`, app `172.28.0.11`,
  шлюз `172.28.0.1`. Порт PostgreSQL наружу не публикуется; приложение доступно только
  из сети compose.
- nginx сам выставляет в приложение `X-Forwarded-For`/`X-Real-IP` равными реальному IP
  клиента (`$client_ip`), клиентские значения этих заголовков игнорируются. На админском
  порту `8081` запрос с хоста (источник `172.28.0.1` или `127.0.0.1`) отображается в
  `127.0.0.1` через `map`.
- Приложение доверяет `X-Forwarded-*` только от `172.28.0.10` (`ReverseProxy:KnownProxies`
  в compose, `UseForwardedHeaders` подключается только при непустом списке). Поэтому при
  прямом запросе в обход nginx подмена заголовка не действует — в журнал попадает реальный
  IP источника.
- `IpAccessMiddleware` (после `UseRouting`, до `UseAuthorization`) нормализует IP, ищет
  привязку в `ip_access_entries`, применяет `IpAccessPolicy` и сохраняет результат в
  `ClientContext`; обновляет `LastSeenAt` не чаще раза в 15 секунд. `AuditLogMiddleware`
  стоит после него и пишет запись в отдельном DI-скоупе в `finally`, поэтому в журнал
  попадают и отказы 403/404/400, и ошибки.

### Схема базы данных

Миграции EF Core (2 шт.) применяются при старте `DbInitializer`; если таблицы пусты,
выполняется стартовый импорт демо-файла. Все имена таблиц и столбцов — snake_case.

| Таблица | Поля | Связи и ограничения |
|---|---|---|
| `slots` | `id` (PK, `С-N`), `date`, `start_time`, `end_time`, `zone`, `capacity` | `capacity > 0`, `end_time > start_time`; индекс `date` |
| `couriers` | `id` (PK, `К-N`), `full_name`, `phone`, `transport`, `zone`, `capacity` | `capacity > 0`; индекс `zone` |
| `orders` | `id` (PK, `З-N`), `client_name`, `address`, `zone`, `slot_id`, `courier_id`, `weight_kg(10,2)`, `amount(12,2)`, `status` (`New`/`Assembled`/`InTransit`/`Delivered`) | `slot_id → slots.id` (`RESTRICT`), `courier_id → couriers.id` (`SET NULL`); `weight_kg > 0`, `amount >= 0`; индексы `slot_id`, `courier_id`, `status` |
| `ip_access_entries` | `id`, `ip_address`, `role` (`Admin`/`Client`/`Denied`), `device`, `comment`, `ttl_hours`, `created_at`, `expires_at`, `last_seen_at` | уникальный индекс `ip_address`; `ttl_hours IS NULL OR ttl_hours > 0` |
| `import_runs` | `id`, `file_name`, `started_at`, `completed_at`, `imported_by_ip`, `total_rows`, `accepted_rows`, `error_count`, `conflict_count`, `sheet_stats_json` (`jsonb`) | индекс `started_at` |
| `import_issues` | `id`, `import_run_id`, `sheet`, `row_number`, `entity_id`, `severity` (`Error`/`Conflict`), `code`, `message`, `related_entity_id` | `import_run_id → import_runs.id` (`CASCADE`); индексы `import_run_id`, `severity` |
| `audit_logs` | `id` (bigint), `timestamp`, `ip_address`, `role`, `method`, `path`, `action`, `result` (`Success`/`Denied`/`Failed`), `status_code`, `details` | индексы `timestamp`, `ip_address`, `result` |

## Роли по IP и маршруты

| Ситуация | Роль (`ClientContext`) | Доступ |
|---|---|---|
| Запись `Admin` и TTL не истёк | Администратор | всё |
| Запись `Client` и TTL не истёк | Клиент | «Мои заказы» (`/MyOrders`, `/` перенаправляет туда) |
| Запись `Denied` | Запрещён | 403 «Доступ для этого IP-адреса запрещён в списке доступа.» |
| `expires_at <= now` | Срок действия истёк | 403 «Срок действия привязки IP истёк (… UTC). Добавьте IP заново или продлите TTL.» |
| Записи нет, IP = localhost (`127.0.0.1`/`::1`) | Администратор (рабочее место администратора) | всё |
| Записи нет, другой IP | Нет доступа | 403 «IP-адрес отсутствует в списке доступа.» |

`IpAccessPolicy.Evaluate` — чистая функция без БД и HTTP. Нормализация адресов
(`IpAddressHelper.Normalize`) сводит IPv4-mapped IPv6 и `::1` к `127.0.0.1`; формы
`/Access` принимают только строгий канонический IPv4.

| Маршрут | Роль | Назначение |
|---|---|---|
| `/` | Admin, Client | Дашборд администратора (счётчики, последний импорт); клиента перенаправляет на `/MyOrders` |
| `/MyOrders` (`?client=Имя`) | Client, Admin | Выбор покупателя (запоминается в cookie `delivery_client`), карточки заказов: состав, слот, статус «Курьер назначен»/«Курьер ещё не назначен», имя курьера |
| `/Dispatch`, `POST /Dispatch/Assign`, `POST /Dispatch/Move` | Admin | Диспетчерская: назначение/снятие курьера, перенос в другой слот, загрузка курьеров; конфликты возвращаются до записи в БД |
| `/Import`, `POST /Import/Upload`, `/Import/Details/{id}` | Admin | Загрузка `.xlsx` (до 10 МБ) или демо-файла, отчёт об импорте |
| `/Access`, `POST /Access/Add`, `/Access/Update`, `/Access/Delete` | Admin | Белый список IP: роль, устройство, комментарий, TTL 1…8760 ч (пусто — бессрочно); защита текущего IP от удаления и снятия роли |
| `/Audit` | Admin | Аудит-журнал: фильтры `ip` (частичное совпадение), `result`, `role`, `period` (`1h`/`24h`/`7d`), `search` (действие/путь/детали), `page` |
| `/Home/Privacy`, `/Home/Error` | без проверки IP | Служебные страницы (`[AllowAnonymousIp]`) |

TTL: при добавлении и при сохранении изменений `expires_at = now + ttl_hours`, то есть
продление TTL отсчитывает срок заново. Несколько заказов в одном слоте — норма; пересечение
окон курьера проверяется как пересечение полуинтервалов `[start, end)` в пределах одного дня
(стык 12:00 конфликтом не считается).

## Запуск

### Windows + Docker Desktop (реальный телефон в LAN)

Docker Desktop NAT-ит published-порты: запрос с телефона приходит в контейнер от шлюза
`172.28.0.1`, а не от IP телефона. Поэтому публичный вход идёт через relay на хосте,
который передаёт реальный IP в nginx по PROXY protocol.

Требования: Docker Desktop (Linux-контейнеры), PowerShell, телефон и ноутбук в одной сети
без изоляции клиентов.

```powershell
cd dostavka
docker compose -f docker-compose.yml -f docker-compose.relay.yml up -d --build

# во втором окне (при запуске от администратора само добавит правило брандмауэра
# «Dostavka relay 8081» для входящего TCP 8081)
powershell -ExecutionPolicy Bypass -File scripts\relay.ps1
```

- Админка (ВМ/хост): <http://localhost:8080> — роль «Администратор» (`127.0.0.1`).
- Публичный вход (телефон, ноутбук соседа): `http://<LAN-IP ноутбука>:8081/`.
  LAN-IP узнать: `Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' }`.
- Внутри контейнеров: nginx `172.28.0.10`, app `172.28.0.11`, db `5432` (наружу не
  опубликованы); на хосте опубликованы только `127.0.0.1:8080` (админка) и
  `127.0.0.1:8082` (PROXY protocol для relay).

### Linux / учебная ВМ (Docker Engine)

Relay не нужен: базовый compose публикует `8081:80`, и nginx видит реальный IP клиента.

```bash
docker compose up -d --build
# админка: http://localhost:8080
# публичный вход: http://<IP машины>:8081/
```

### Переменные окружения compose

| Переменная | По умолчанию | Назначение |
|---|---|---|
| `POSTGRES_PASSWORD` | `delivery_dev_password` | пароль пользователя `delivery` в PostgreSQL |
| `NGINX_PORT` | `8081` | публичный порт nginx (базовый compose) |
| `NGINX_ADMIN_PORT` | `8080` | loopback-порт админского входа |
| `NGINX_RELAY_PORT` | `8082` | loopback-порт PROXY protocol (только relay-оверрайд) |

### Остановка, сброс, очистка журнала

```powershell
# остановить (Windows с relay-оверрайдом)
docker compose -f docker-compose.yml -f docker-compose.relay.yml down
# остановить и удалить базу с volume (при следующем старте снова сработает автоимпорт)
docker compose -f docker-compose.yml -f docker-compose.relay.yml down -v
# очистить только аудит-журнал перед чистой демонстрацией
docker compose exec -T db psql -U delivery -d delivery -c "TRUNCATE audit_logs RESTART IDENTITY;"
```

### Локальный запуск без Docker

Нужен PostgreSQL на `localhost:5432` с базой `delivery`, пользователем `delivery` и
паролем `delivery_dev_password` (строка подключения в `src/Delivery.Web/appsettings.json`).
Миграции и стартовый импорт выполнит `DbInitializer`.

```powershell
dotnet run --project src\Delivery.Web
# http://localhost:5158 — localhost определяется как администратор
```

## Демо-данные и импорт Excel

При старте на пустой базе `DbInitializer` применяет миграции и импортирует
`App_Data/Вариант-03-Доставка.xlsx` (копируется из `data/` при сборке) с IP `127.0.0.1` —
стек готов к демонстрации одной командой. Повторный импорт доступен на `/Import`:
загрузить свой `.xlsx` или нажать «Демо-файл варианта».

Демо-файл: **53 строки данных** (28 заказов, 8 курьеров, 13 слотов, 4 IP-доступа),
принято **49** (24 заказа, 8 курьеров, 13 слотов, 4 IP), замечаний **5**:

| Лист | Строка | Объект | Вид | Код | Причина |
|---|---|---|---|---|---|
| Заказы | 29 | `З-1030` | Конфликт | `courier_overlap` | Курьер `К-7` уже назначен на `З-1031` (слот `С-203`); пересечение окон 22.12.2026, 11:00–12:00 |
| Заказы | 30 | `З-1031` | Конфликт | `courier_overlap` | Вторая сторона того же пересечения с `З-1030` (слот `С-201`); один конфликт на две строки |
| Заказы | 31 | `З-1032` | Ошибка | `order_zone_mismatch` | Зона заказа «Юг» не совпадает с зоной слота `С-301` («Север») |
| Заказы | 31 | `З-1032` | Конфликт | `courier_zone_mismatch` | Курьер `К-3` обслуживает «Юг», а слот `С-301` — «Север» |
| Заказы | 32 | `З-1033` | Ошибка | `slot_not_found` | Слот `С-999` не найден в листе «Слоты» |

Отчёт `/Import/Details/1`: всего 53, принято 49; **конфликтов — 2 (строк в отчёте
конфликтов — 3); ошибок — 2 (из них ошибок слота — 1)**. Строки с ошибкой или конфликтом
в БД не загружаются. «Курьер занят» — это конфликт между строками/назначением, а не
ошибка формата времени: неверное время слота (`slot_time_invalid`) отбрасывает строку
слота ещё при разборе, а `courier_overlap` возникает у корректных строк, когда у курьера
уже есть заказ на пересекающемся окне.

Правила импорта: листы «Заказы», «Курьеры», «Слоты», «IP-доступ»; обязательные поля,
форматы ID (`С-`, `К-`, `З-` + цифры), даты (`yyyy-MM-dd`, `dd.MM.yyyy` и др.), время
(`ЧЧ:ММ`, `H:mm`), положительные вес/вместимость, неотрицательная сумма, статус из
справочника; дубли ID; ссылки заказа на принятые слот и курьера; зоны; пересечения окон
курьера. Ошибки — нарушение строки, конфликты — противоречие между строкой и справочником
или другой строкой. При повторном импорте справочники и заказы заменяются, история
запусков и отчётов остаётся; записи IP из файла обновляются, добавленные вручную по другим
адресам — сохраняются. Весь импорт выполняется в одной транзакции.

## Аудит-журнал

`AuditLogMiddleware` записывает каждый запрос к приложению, кроме статики
(`/css`, `/js`, `/lib`, `/favicon.ico`): время, IP из `ClientContext`, роль, метод, путь
с query, человекочитаемое действие (`AuditActionCatalog`), результат и HTTP-статус,
детали отказа/ошибки. Классификация результата: `< 400` — `Success` (включая редиректы
302), `401`/`403` — `Denied`, остальные `>= 400` — `Failed` (404, 400 антифоржери, 500).
Запись идёт в отдельном DI-скоупе в `finally`, так что сбой журналирования не ломает ответ,
а отказы и исключения всё равно фиксируются.

Страница `/Audit` доступна только администратору: фильтры по IP (частичное совпадение,
`ILike` с экранированием `%`, `_`, `\`), результату, роли, периоду (`1h`/`24h`/`7d`),
поиск по действию/пути/деталям, пагинация по 50 записей и сводка (найдено, отказов,
ошибок, уникальных IP). Запросы, заблокированные на уровне nginx (`deny 192.168.4.47`),
до приложения не доходят и в журнал не попадают — это второй слой фильтрации.

## Runbook: «сменился IP телефона»

Ситуация: телефон после перезагрузки/переподключения получил новый IP, которого нет в
списке доступа.

1. На телефоне страница `403` «IP-адрес отсутствует в списке доступа» с полем «Ваш
   IP-адрес»; приложение уже записало попытки в журнал (роль «Нет доступа», результат
   «Отказ», 403, детали «IP-адрес отсутствует в списке доступа.»).
2. Администратор на `http://localhost:8080/Audit` выбирает период «За последний час» и
   результат «Отказ» или вводит новый IP телефона в поле «IP-адрес» — находит свежие
   записи с этим IP.
3. На `/Access` добавляет новый IP: роль `Клиент`, устройство «Телефон», TTL `24` ч (или
   пусто — бессрочно). Появится сообщение «IP-адрес «…» добавлен: роль «Клиент», TTL — 24 ч.».
4. Телефон обновляет страницу: `/` → `302 /MyOrders` → «Мои заказы»; выбирает покупателя и
   видит заказы, статус «Курьер назначен» и имя курьера.
5. Старую привязку в `/Access` удаляют кнопкой «Удалить» (после проверки новой). Со старого
   IP приходит `403` «IP-адрес отсутствует в списке доступа» и запись в журнал.
6. Если истёк TTL: в `/Access` статус «Срок истёк», в журнале роль «Срок действия истёк» и
   детали «Срок действия привязки IP истёк (… UTC). Добавьте IP заново или продлите TTL.».
   Нужно сохранить запись с новым TTL в таблице (срок отсчитается заново) или добавить IP
   заново.

Текущий IP, с которого открыта админка, удалить или понизить в роли нельзя — защита от
самоблокировки. Если телефон не подключается к `http://<LAN-IP>:8081/` на Windows, см.
раздел «Если что-то пошло не так» в [`docs/defense.md`](docs/defense.md).

## Эксперименты с `X-Forwarded-For` и сменой IP

Подробный протокол — [`docs/experiments.md`](docs/experiments.md); кратко:

- клиент с `X-Forwarded-For: 127.0.0.1` / `X-Real-IP: 127.0.0.1` / `Forwarded` на публичном
  входе остаётся клиентом: `/` → `302 /MyOrders`, `/Dispatch` → `403` «Недостаточно прав»;
  неизвестный IP → `403` «IP-адрес отсутствует в списке доступа»; в аудите — реальный IP
  клиента, записей `127.0.0.1` на `/Dispatch` с отказом — **0**;
- nginx перезаписывает клиентские `X-Forwarded-For`/`X-Real-IP` значением `$client_ip`;
  приложение доверяет `X-Forwarded-*` только от nginx `172.28.0.10` и только если
  `ReverseProxy:KnownProxies` не пуст;
- прямой запрос на `172.28.0.11:8080` в обход nginx с подменой заголовка → `403` в аудите
  с реальным IP контейнера-источника (`172.28.0.3`); записей с IP nginx `172.28.0.10` — 0;
- админ с `localhost:8080` с подменой → `200`, в аудите `127.0.0.1` («Администратор»);
- `192.168.4.47` отсекается nginx (`deny`) своей страницей 403 и в аудит приложения не
  попадает;
- relay на Windows: запрос на `http://192.168.1.69:8081/` приходит в приложение как
  `192.168.1.69`, а не `127.0.0.1`/`172.28.0.1`/`172.28.0.10`.

Проверки: сценарий этапа 8 — **56/56**, relay — **12/12**, сырой PROXY protocol — **11/11**,
регрессия compose (nginx + админка/формы/аудит) — **29/29** и **20/20**.

## Тесты и CI

```powershell
dotnet build Delivery.sln -c Release
dotnet test Delivery.sln -c Release
```

- 88 тестов xUnit: 86 юнит-тестов (Excel-импорт 13, IP-политика и нормализация 27,
  `ConflictService`/пересечения 11, аудит и классификация 34, smoke 1) и 2 интеграционных
  теста на настоящем PostgreSQL (`WebApplicationFactory<Program>` + `TestClientIpStartupFilter`):
  1. сквозной сценарий: отчёт импорта, счётчики, роли, отказ 403, защита от подмены
     `X-Forwarded-For`, аудит без записей с IP nginx;
  2. два диспетчера одновременно назначают одного курьера на пересекающиеся слоты —
     ровно одно назначение успешно, второй получает `courier_overlap`/`CourierBusy`.
- Интеграционные тесты пересоздают базу `delivery_test` на PostgreSQL. Строка подключения
  задаётся переменной `DELIVERY_TEST_CONNECTION` (по умолчанию
  `Host=localhost;Port=5432;Database=delivery_test;Username=delivery;Password=delivery_dev_password`).
  Для локального запуска подойдёт контейнер:
  `docker run --name delivery-postgres-dev -e POSTGRES_USER=delivery -e POSTGRES_PASSWORD=delivery_dev_password -e POSTGRES_DB=delivery -p 5432:5432 -d postgres:17-alpine`.
- CI (`.github/workflows/ci.yml`): на каждый push и pull_request — `ubuntu-latest`, сервис
  `postgres:17-alpine` (`delivery_test`), .NET SDK `10.0.x`, `restore` → `build Release` →
  `test Release` с `DELIVERY_TEST_CONNECTION`.

## Подготовка к защите

Чек-лист демонстрации, ответы на вопросы варианта и разбор фрагментов кода —
[`docs/defense.md`](docs/defense.md). Ключевые тезисы:

- вход с телефона работает после добавления его IP в `/Access`; ноутбук соседа без записи
  получает `403` «IP-адрес отсутствует в списке доступа», после 5 попыток его IP виден в
  `/Audit` с ролью «Нет доступа»;
- подмена `X-Forwarded-For` не даёт прав: nginx перезаписывает заголовок, а приложение
  доверяет ему только от nginx (`KnownProxies`);
- приложение видит реальный IP клиента, а не IP контейнера nginx/приложения или шлюза;
- «курьер занят» (`courier_overlap`, `ConflictKind.CourierBusy`, конфликт) — не то же, что
  «неверный формат времени» (`slot_time_invalid`, `Error`, ошибка при разборе строки);
- два диспетчера одновременно: транзакция + `SELECT … FOR UPDATE` на заказ и курьеров +
  повторная проверка `ConflictService` до записи; успешен ровно один, второй получает
  конфликт и откат;
- при назначении с ВМ в журнале `127.0.0.1` («Администратор»), а не `172.28.0.1`/`172.28.0.10`.

## Структура проекта

```text
dostavka/
├─ src/
│  ├─ Delivery.Core/               # домен, парсер Excel, EF Core, конфликты, IP-политика, аудит-классификатор
│  │  ├─ Audit/                    # AuditActionCatalog, AuditResultClassifier
│  │  ├─ Data/                     # AppDbContext, миграции (InitialCreate, AddImportRunSheetStats)
│  │  ├─ Entities/                 # Slot, Courier, Order, IpAccessEntry, ImportRun, ImportIssue, AuditLog
│  │  ├─ Import/                   # ExcelImportParser (+ .Slots/.Couriers/.Orders/.Ip), ImportService, коды замечаний
│  │  ├─ Security/                 # IpAccessPolicy, IpAddressHelper
│  │  └─ Services/                 # ConflictService, ScheduleFormat, DispatchService, IpAccessAdminService
│  └─ Delivery.Web/                # MVC-приложение
│     ├─ Controllers/              # Home, MyOrders, Dispatch, Import, Access, Audit
│     ├─ Infrastructure/           # DbInitializer (миграции + стартовый импорт)
│     ├─ Security/                 # IpAccessMiddleware, AuditLogMiddleware, IpAccessFilter, ClientContext
│     ├─ Models/, Views/           # представления Bootstrap
│     └─ Program.cs                # конвейер, DI, условный UseForwardedHeaders
├─ tests/Delivery.Tests/           # 86 юнит + 2 интеграционных теста (xUnit)
├─ data/Вариант-03-Доставка.xlsx   # демо-файл варианта
├─ nginx/default.conf              # опубликованные порты, realip/PROXY protocol, deny, X-Forwarded-For
├─ scripts/relay.ps1               # PROXY-relay для Docker Desktop (Windows)
├─ Dockerfile                      # multi-stage сборка приложения
├─ docker-compose.yml              # db + app + nginx
├─ docker-compose.relay.yml        # override портов для Docker Desktop
├─ docs/experiments.md             # протокол экспериментов
├─ docs/defense.md                 # материалы к защите
└─ .github/workflows/ci.yml        # CI: сборка и тесты на PostgreSQL
```

## Примечания

- Пароль БД по умолчанию (`delivery_dev_password`) предназначен только для учебного
  локального стенда; в реальном окружении задайте `POSTGRES_PASSWORD`.
- Демо-привязки `192.168.4.25` и `192.168.4.31` имеют TTL 24 ч: после истечения они дают
  `403` «Срок действия привязки IP истёк» — продлите TTL в `/Access` или выполните
  `down -v` для сброса к демо-состоянию.
- `docker compose … down -v` удаляет volume `pgdata` вместе с вручную добавленными IP и
  журналом; при следующем старте снова выполнится автоимпорт демо-файла.
- `scripts/relay.ps1` рассчитан на демонстрационный стенд: держит соединение не дольше
  5 минут; стенд работает по HTTP (TLS в nginx не настроен).
