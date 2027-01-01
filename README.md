# Task Manager

Cohort 10 — .NET Fullstack (.NET+ReactJS) assignment for Saad Mudassar.

## Requirements

- .NET 10 SDK
- Node.js 24
- SQL Server LocalDB 2022

## First-time setup

The database is created automatically when the API starts. To get an admin account,
choose your own email and password (6+ characters with upper case, lower case, a digit
and a symbol). They are stored outside the repository:

    dotnet user-secrets set "Admin:Email" "you@example.com" --project backend/TaskManager.Api
    dotnet user-secrets set "Admin:Password" "<your password>" --project backend/TaskManager.Api

Everyone who registers through the API gets the regular User role.

## Run

API (http://localhost:5279):

    dotnet run --project backend/TaskManager.Api --launch-profile http

Frontend (http://localhost:5173), in a second terminal:

    cd frontend
    npm install
    npm run dev

## Test

    dotnet test backend/TaskManager.slnx

## Logs

Serilog writes to the console and to a daily file,
`backend/TaskManager.Api/logs/taskmanager-<date>.log`. Error responses contain a `traceId`; search the log for its second part to find the cause.

## Change the database

After editing the models, create a migration; it is applied on the next start:

    dotnet tool restore
    dotnet dotnet-ef migrations add <Name> --project backend/TaskManager.Api --output-dir Data/Migrations
