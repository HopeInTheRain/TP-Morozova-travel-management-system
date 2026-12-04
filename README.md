# TP-Morozova-travel-management-system
Information system "Travel" — курсовой проект по дисциплине «Технологии программирования».

## Веб-интерфейс

После настройки баз и миграций откройте `TravelManagement.sln` в Visual Studio 2022 (17.11 или новее), выберите **«Путешествия — все сервисы»** рядом с кнопкой запуска и нажмите **F5**. Профиль запускает справочник, авторизацию, поездки и WebClient. Сайт откроется на `http://localhost:5024`.

Если профиль скрыт, включите **Enable Multi-Project Launch Profiles** в **Tools → Options → Environment → Preview Features**. Без Visual Studio можно запустить проекты отдельно, по одной команде в каждом терминале из корня решения.

```powershell
dotnet run --project TravelManagement.csproj --launch-profile http
dotnet run --project AuthService/AuthService.csproj --launch-profile http
dotnet run --project TripService/TripService.csproj --launch-profile http
dotnet run --project WebClient/WebClient.csproj --launch-profile http
```

Откройте `http://localhost:5024`. Гостю доступны каталог и поиск. После регистрации и входа путешественник может рассчитать и сохранить маршрут, затем открыть его в разделе «Мои поездки». Для планирования в справочнике должна быть хотя бы одна страна с местом.

`WebClient` отдаёт страницы и передаёт запросы по HTTP сервисам. У него нет собственной базы данных. При необходимости адреса сервисов задаются через `Services:Catalog`, `Services:Auth` и `Services:Trips` в настройках WebClient.

В подробностях сохранённой поездки доступны расходы, остаток бюджета, документы и впечатления. Можно прикрепить документ или скачать его из списка. Заметки и фотографии добавляются после завершения поездки. Файлы ограничены 5 МБ.

Администратор управляет странами и местами, рассматривает заявки и скачивает отчёты в разделе «Управление». Путешественник может отправить заявку через «Предложить место» и проверить решение администратора в «Моих предложениях». Для отчётов нужен запущенный TripService с API популярности направлений.

Миграция SeedCatalogCountries добавляет 249 стран и территорий по ISO 3166-1. Существующие записи сохраняются. Места в этой миграции не создаются.

Предложенное место сразу доступно автору в списке остановок на экране «Новая поездка». До одобрения его видит автор, а администратор видит заявку в очереди модерации. После одобрения место появляется в общем каталоге. При отклонении оно остаётся личным и доступным автору для маршрутов. Сохранённые маршруты используют записанные при создании названия и цены.

Примените миграции справочника и TripService из разделов ниже. Запросы расчёта и создания поездки принимают в каждой остановке либо placeId из общего каталога, либо suggestionId личного места.

## Сервис справочника

Первый сервис запускается из существующего проекта `TravelManagement.csproj`. Он управляет таблицами `Countries` и `Places` в MySQL через `ApplicationDbContext` и Pomelo. Используйте существующий секрет `ConnectionStrings:DefaultConnection` или переменную окружения `ConnectionStrings__DefaultConnection`. Версию сервера можно задать в `Catalog:MySqlVersion`. По умолчанию используется MySQL 8.0.

```powershell
dotnet run --launch-profile http
```

Swagger доступен по адресу `http://localhost:5119/swagger`. Запросы к `/api/CountriesApi` и `/api/PlacesApi` читают и изменяют справочник. `/health/live` проверяет работу приложения, а `/health/ready` проверяет подключение к MySQL. При запуске сервис не меняет схему базы.

## Сервис авторизации

`AuthService/AuthService.csproj` запускается отдельно на порту 5051. Для него настройте свою базу MySQL, например `travel_auth`. Настройка подключения к справочнику здесь не используется.

```powershell
dotnet user-secrets set 'ConnectionStrings:AuthConnection' (Read-Host 'Строка подключения к базе авторизации') --project AuthService/AuthService.csproj
dotnet ef database update --project AuthService/AuthService.csproj --startup-project AuthService/AuthService.csproj -- --environment Development
dotnet run --project AuthService/AuthService.csproj --launch-profile http
```

Для создания администратора выполните из корня решения отдельную команду. Если логин уже зарегистрирован, роль этого аккаунта не меняется.

```powershell
$env:Auth__AdminLogin = 'admin'
$env:Auth__AdminPassword = [System.Net.NetworkCredential]::new('', (Read-Host 'Пароль администратора' -AsSecureString)).Password
try {
    dotnet run --project AuthService/AuthService.csproj --launch-profile http -- --create-admin
} finally {
    Remove-Item Env:Auth__AdminPassword
}
```

Обычная регистрация создаёт путешественника. Вход выдаёт токен на восемь часов. Проверка сеанса по `GET /api/auth/session` возвращает ID, логин и роль действующего пользователя. Выход отзывает токен. Примеры запросов находятся в [AuthService.http](AuthService/AuthService.http).

## Права доступа и предложения мест

Чтение стран и мест открыто всем. Для добавления, изменения или удаления записи каталога нужен токен администратора. Справочник проверяет токен и роль по HTTP в AuthService. Адрес AuthService задаётся через `Services:Auth` и по умолчанию равен `http://localhost:5051`.

Перед использованием предложений примените миграцию к базе справочника. Она добавляет таблицу `PlaceSuggestions`.

```powershell
dotnet ef database update --project TravelManagement.csproj --startup-project TravelManagement.csproj -- --environment Development
```

| Кто | Запрос | Результат |
|---|---|---|
| Путешественник | `POST /api/place-suggestions` | Предлагает место в существующей стране |
| Путешественник | `GET /api/place-suggestions/mine` | Видит свои заявки и их статусы |
| Администратор | `GET /api/place-suggestions/pending` | Видит заявки, ожидающие решения |
| Администратор | `POST /api/place-suggestions/{id}/approve` | Одобряет заявку и публикует место в общей транзакции MySQL |
| Администратор | `POST /api/place-suggestions/{id}/reject` | Отклоняет заявку без публикации |

Для закрытых запросов передавайте `Authorization: Bearer <токен>`. В Swagger можно добавить токен через **Authorize**. Запросы для ручной проверки есть в [TravelManagement.http](TravelManagement.http).

## Сервис поездок

`TripService/TripService.csproj` запускается отдельно на порту 5074. Укажите строку подключения к выделенной базе MySQL, например `travel_trips`. Не используйте базу справочника или авторизации.

```powershell
dotnet user-secrets set 'ConnectionStrings:TripConnection' (Read-Host 'Строка подключения к базе поездок') --project TripService/TripService.csproj
dotnet ef database update --project TripService/TripService.csproj --startup-project TripService/TripService.csproj -- --environment Development
dotnet run --project TripService/TripService.csproj --launch-profile http
```

Для расчёта должны быть запущены справочник и авторизация. Их адреса задаются через `Services:Catalog` и `Services:Auth`. По умолчанию это `http://localhost:5119` и `http://localhost:5051`. Поездки хранятся в таблицах `Trips` и `TripStop`. Сервис сохраняет названия и цены вместе с маршрутом, поэтому история читается после изменений в справочнике.

Путешественник проверяет цену через `POST /api/trips/quote`, сохраняет маршрут через `POST /api/trips` и читает свою историю через `GET /api/trips` и `GET /api/trips/{id}`. Сохранение пересчитывает цену по текущим тарифам. В ПЗ числовые коэффициенты не заданы. В этой версии с июня по август дневная цена выше на 20%, а для остановки от семи дней применяется скидка 10%. Примеры запросов находятся в [TripService.http](TripService/TripService.http).

### Расходы и бюджет

Миграция `AddTripExpenses` добавляет расходы и пять категорий в базу поездок. Применяется той же командой `dotnet ef database update` для TripService. Путешественник получает категории через `GET /api/trips/expense-categories`, а в своей поездке может просматривать, добавлять, редактировать и удалять расходы через `/api/trips/{tripId}/expenses`.

Дата расхода должна попадать в даты поездки и не может быть позже текущей даты по Москве. Остаток бюджета равен плановому бюджету в рублях минус рублёвые расходы. Остальные валюты отображаются отдельными итогами без конвертации. Отрицательный остаток показывает перерасход. Ответы после добавления, изменения и удаления содержат обновлённый бюджет.

### Документы и впечатления

Миграция `AddTripJournal` добавляет таблицы `Documents` и `Impressions` в базу TripService. Она применяется командой `dotnet ef database update` для TripService. Файлы до 5 МБ хранятся в MySQL. Все запросы требуют токен путешественника, и доступ к записям есть только у владельца поездки.

| Запрос | Что делает |
|---|---|
| `GET /api/trips/{tripId}/documents` | Список документов |
| `POST /api/trips/{tripId}/documents` | Загрузка документа. Поля формы `title`, `documentType`, `file` |
| `GET /api/trips/{tripId}/documents/{id}/download` | Скачивание документа |
| `DELETE /api/trips/{tripId}/documents/{id}` | Удаление документа |
| `GET /api/trips/{tripId}/impressions` | Список впечатлений |
| `POST /api/trips/{tripId}/impressions` | Добавление заметки, фото JPEG или PNG. Поля формы `comment`, `photo` |
| `PUT /api/trips/{tripId}/impressions/{id}` | Изменение текста заметки. JSON с полем `comment` |
| `GET /api/trips/{tripId}/impressions/{id}/photo` | Скачивание фотографии |
| `DELETE /api/trips/{tripId}/impressions/{id}` | Удаление впечатления |

Загрузка отправляется как `multipart/form-data`. Документы можно прикреплять к запланированной поездке. Впечатления можно добавлять, когда дата окончания уже прошла по московскому времени.

### Отчёт по популярным направлениям

Администратор запрашивает отчёт через `GET /api/reports/directions?from=2027-07-01&to=2027-07-31`. Поездка входит в отчёт, если её даты пересекаются с заданным периодом, включая границы. Если в маршруте несколько остановок в одной стране, поездка засчитывается для этой страны один раз. В отчёте используются названия, сохранённые в маршрутах, поэтому изменения в справочнике не стирают статистику.

Запрос `GET /api/reports/directions/export` с теми же датами возвращает CSV в UTF-8 с разделителем `;`. Оба запроса требуют токен администратора. Отчёт читается из базы поездок и не требует отдельной миграции.

## Демонстрация API и тесты

На защите запустите профиль **«Путешествия — все сервисы»**. Откройте [Swagger справочника](http://localhost:5119/swagger) и выполните `GET /api/PlacesApi` через **Try it out → Execute**. Можно показать код `200 OK` и JSON с идентификатором места, названием, страной и базовой ценой.

Файл [ApiDemo.http](ApiDemo.http) содержит пошаговые запросы ко всем трём сервисам. Откройте его в Visual Studio и нажимайте **Send Request** над выбранным запросом. Для входа используйте локальную копию файла с демонстрационной учётной записью, а токен из ответа подставьте в `travelerToken`. Заполните `countryId` и `placeId` значениями из ответа каталога. Затем сравните ответ `200` с ценой предварительного расчёта и ответ `401` при запросе истории без токена.

Запуск модульных тестов и запись отчёта TRX:

```powershell
dotnet test TripService.Tests/TripService.Tests.csproj --logger trx
```

Проект `TripService.Tests` также доступен через **Тест → Обозреватель тестов**. Для модульных тестов запуск сервисов и базы MySQL не требуется.
