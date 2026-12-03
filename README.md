# TP-Morozova-travel-management-system
Information system "Travel" — курсовой проект по дисциплине «Технологии программирования».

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
