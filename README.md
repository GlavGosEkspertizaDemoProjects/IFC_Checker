# 🏗️ IFC Checker — Валидация BIM-моделей

Веб-приложение для автоматической проверки IFC-файлов (BIM-модели) на соответствие строительным нормам (СП).

## Архитектура

```
┌─────────────────────────────────────────────────────────────────┐
│                        Docker Network                            │
│                                                                  │
│  ┌──────────────┐     ┌──────────────────┐    ┌─────────────┐  │
│  │   Frontend   │────▶│     Backend      │───▶│  PostgreSQL  │  │
│  │ React + TS   │◀────│  .NET 8 + SignalR│    │   (EF Core)  │  │
│  │  (Nginx:80)  │ WS  │    (:8080)       │    │   (:5432)    │  │
│  └──────────────┘     └────────┬─────────┘    └─────────────┘  │
│         :3000                   │                                │
│                                 ▼                                │
│                    ┌────────────────────────┐                    │
│                    │   Channel<T> Queue     │                    │
│                    │   BackgroundService    │                    │
│                    │   (Validation Worker)  │                    │
│                    └────────────────────────┘                    │
└─────────────────────────────────────────────────────────────────┘
```

## Стек технологий

| Компонент | Технология |
|-----------|------------|
| Backend | C# .NET 8, Minimal API, SignalR |
| Frontend | React 18, TypeScript, Vite |
| База данных | PostgreSQL 16, EF Core |
| Очередь | Channel\<T\> (в памяти) |
| Контейнеризация | Docker, docker-compose |
| Логирование | Serilog |
| Тесты | xUnit |

## Правила валидации

1. **Мин. толщина ж/б стены** (СП 63.13330.2018) — не менее 140 мм
2. **Мин. толщина кирпичной стены** (СП 15.13330.2020) — не менее 120 мм
3. **Наличие материала** — у элемента должен быть назначен материал
4. **Мин. площадь плиты** — не менее 0.5 м² (условное правило)

## Быстрый старт

### Via Docker (рекомендуется)

```bash
docker-compose up --build
```

- Frontend: http://localhost:3000
- Backend API: http://localhost:8080
- Swagger: http://localhost:8080/swagger

### Локальная разработка

**Backend:**
```bash
cd backend
dotnet restore
dotnet run
```

**Frontend:**
```bash
cd frontend
npm install
npm run dev
```

**Тесты:**
```bash
dotnet test tests/IfcChecker.Tests.csproj
```

## API Endpoints

| Метод | Путь | Описание |
|-------|------|----------|
| POST | `/api/upload` | Загрузка IFC-файла |
| GET | `/api/jobs` | Список всех задач |
| GET | `/api/jobs/{id}` | Статус конкретной задачи |
| WS | `/ws/validation` | SignalR Hub (real-time) |

## Скриншоты

> Добавьте скриншоты интерфейса после запуска

## Структура проекта

```
IFC_Checker/
├── backend/
│   ├── Models/
│   │   └── ValidationJob.cs
│   ├── Data/
│   │   └── AppDbContext.cs
│   ├── Validation/
│   │   └── ValidationRules.cs
│   ├── Parsing/
│   │   └── IfcFileParser.cs
│   ├── Services/
│   │   ├── ValidationWorker.cs
│   │   └── ValidationHub.cs
│   ├── Program.cs
│   ├── IfcChecker.csproj
│   └── Dockerfile
├── frontend/
│   ├── src/
│   │   ├── App.tsx
│   │   ├── main.tsx
│   │   └── index.css
│   ├── package.json
│   ├── vite.config.ts
│   ├── nginx.conf
│   └── Dockerfile
├── tests/
│   ├── ValidationRulesTests.cs
│   └── IfcChecker.Tests.csproj
├── docker-compose.yml
└── README.md
```

## Лицензия

MIT