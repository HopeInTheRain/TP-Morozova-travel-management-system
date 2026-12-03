# TP-Morozova-travel-management-system
Information system "Travel" — курсовой проект по дисциплине «Технологии программирования».

## Сервис справочника

Первый сервис запускается из существующего проекта `TravelManagement.csproj`. Он управляет таблицами `Countries` и `Places` в MySQL через `ApplicationDbContext` и Pomelo. Используйте существующий секрет `ConnectionStrings:DefaultConnection` или переменную окружения `ConnectionStrings__DefaultConnection`. Версию сервера можно задать в `Catalog:MySqlVersion`. По умолчанию используется MySQL 8.0.

```powershell
dotnet run --launch-profile http
```

Swagger доступен по адресу `http://localhost:5119/swagger`. Запросы к `/api/CountriesApi` и `/api/PlacesApi` читают и изменяют справочник. `/health/live` проверяет работу приложения, а `/health/ready` проверяет подключение к MySQL. При запуске сервис не меняет схему базы.
