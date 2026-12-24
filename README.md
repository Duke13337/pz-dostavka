# Доставка · Слоты и курьеры

**Вариант 3.** Диспетчер загружает заказы из Excel, назначает курьеров и меняет время доставки.
Покупатель видит на телефоне свои заказы, окно доставки и имя курьера.
Перед сохранением приложение проверяет зоны, вместимость и пересечения по времени.

## Архитектура

```mermaid
flowchart LR
    phone["Телефон · Wi-Fi"] --> relay["Windows<br/>relay.ps1<br/>:8081"]
    relay -->|"PROXY protocol<br/>127.0.0.1:8082"| nginx
    excel["Excel"] -->|"Форма импорта"| admin["Диспетчер<br/>localhost:8080"]
    admin --> nginx

    subgraph compose["Docker Compose"]
        nginx["nginx<br/>Фильтр IP"] -->|"X-Forwarded-For"| app["app:8080<br/>ASP.NET Core MVC<br/>.NET 10"]
        app -->|"Npgsql"| db[("db:5432<br/>PostgreSQL 17")]
    end
```

На Windows скрипт `relay.ps1` передаёт nginx реальный IP телефона. На Linux телефон подключается
к nginx напрямую через порт `8081`. Приложение определяет роль по IP и записывает результат запроса в журнал.

## Запуск с нуля

Установите Git и Docker с Compose. В Windows запустите Docker Desktop в режиме Linux-контейнеров.

```bash
git clone https://github.com/Duke13337/pz-dostavka.git
cd pz-dostavka
```

**Windows · PowerShell** — оставьте окно со скриптом открытым, пока работаете с телефоном.

```powershell
docker compose -f docker-compose.yml -f docker-compose.relay.yml up -d --build
powershell -NoProfile -File .\scripts\relay.ps1
```

**Linux · Docker Engine**

```bash
docker compose up -d --build
```

При первом запуске приложение создаст таблицы и загрузит [демо-файл Excel](data/Вариант-03-Доставка.xlsx).

1. На компьютере откройте [панель диспетчера](http://localhost:8080/).
2. На телефоне в той же сети откройте `http://<IPv4 компьютера>:8081/`. Для неизвестного IP появится **403**.
3. В разделе [«Доступ по IP»](http://localhost:8080/Access) добавьте **IP телефона** со страницы отказа.
   Выберите роль «Клиент», нужного покупателя и срок доступа (TTL). Нажмите «Добавить IP» и обновите страницу на телефоне.

## Импорт и тесты

- [Отчёт импорта](docs/screenshots/import-report.png) — принято 49 из 53 строк. Два конфликта и две ошибки, одна из них — ссылка на несуществующий слот.
- [GitHub Actions](https://github.com/Duke13337/pz-dostavka/actions) запускает сборку и тесты при каждом push. Для локальной проверки в Windows с .NET 10 SDK выполните `powershell -NoProfile -File .\scripts\check.ps1`.

## Что делать, если у телефона сменился IP

1. Сверьте новый IP в настройках Wi-Fi телефона с записью в [журнале](http://localhost:8080/Audit) по фильтру «Отказ».
2. В разделе [«Доступ по IP»](http://localhost:8080/Access) добавьте новый адрес с ролью «Клиент», тем же покупателем и TTL.
3. Обновите «Мои заказы» на телефоне. Убедитесь, что заказы видны, и удалите старую привязку.
   Если IP прежний и истёк только TTL, укажите новый срок в существующей записи и нажмите «Сохранить».

[Как работает приложение](docs/how-it-works.md) · [Эксперименты с IP](docs/experiments.md)
