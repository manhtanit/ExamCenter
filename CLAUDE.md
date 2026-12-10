# Exam Center

Windows desktop app for a test center: shared Login, Admissions Manager (AM), Delivery Manager (DM) and a
full-screen test. Spec + mockups: `docs/spec/exam-center-desktop-spec.md`. UI text is English (spec).

## Stack
.NET 10 · C# · WPF (MVVM, CommunityToolkit.Mvvm) · ASP.NET Core minimal API · EF Core (PostgreSQL via Npgsql; SQLite for demo/tests).
Package versions live only in `Directory.Packages.props`.

## Layout
- `src/ExamCenter.Contracts` — DTOs + `ApiJson` (enums as `SCHEDULED`…). Shared by API and desktop.
- `src/ExamCenter.Server` — `Data/` (entities, `ExamCenterDb`), `Services/` (Appointment/Attempt/Auth services, stores, seeder), `ExamCenterServer.cs` (DI + `/api/v1` endpoints). `Content/` = exam forms + media.
- `src/ExamCenter.Api` — server host. `--seed-demo` seeds an empty DB.
- `src/ExamCenter.Desktop` — WPF. `Services/` (ApiClient, DemoServer, DialogService, AppNavigator, devices), `ViewModels/`, `Views/`, `Themes/` (Am, Dm, Test, Common).
- `tests/ExamCenter.Server.Tests` — xUnit integration tests over the real API (TestServer + temp SQLite file, `ManualClock`).

## Rules
- Every state change: `expectedVersion` check, audit `AppointmentEvent`, idempotency record — one transaction (`AppointmentService.Transition`). 409 on stale version.
- Server checks permissions on every request (`StaffContext.Has(permission, roomId)`); the client only hides/disables.
- Never log passwords, tokens, photos or signatures.
- Views: code-behind is `InitializeComponent` only, except view-only behaviour (caption buttons, dialog placement, audio player).
  View models own windows via `WindowViewModel` + `DialogService` (never `new Window` from a VM except through DialogService).
- Each window merges its own theme (`/Themes/Am.xaml`, `Dm.xaml`, `Test.xaml`); root `Style=` uses `DynamicResource`.
  UserControls merge the theme too (StaticResource does not see window resources at load time).
- Changing the API shape: update Contracts, the service, `ApiClient`, and tests together.
- New exam form: add `Content/<folder>/form.json` (+ media), bump `version`; forms are inserted on start-up.

## Commands
```
dotnet build ExamCenter.slnx
dotnet test tests/ExamCenter.Server.Tests
dotnet run --project src/ExamCenter.Desktop          # Windows only; demo mode by default
dotnet run --project src/ExamCenter.Api -- --seed-demo
```
Build output filter: `dotnet build 2>&1 | grep -E "error|warn"`. Don't read `bin/` or `obj/`.
WPF can't run on Linux: after XAML edits, check resource keys resolve (each `StaticResource` key must be defined in the file or its merged themes).
