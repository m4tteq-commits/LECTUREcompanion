# ADR-0003 — Windows: .NET 10 LTS + WinUI 3

- **Status:** Propus
- **Data:** 2026-11-24
- **Context:** Aplicația Windows este centrul de administrare, player, editor și AI. Cerința specifică C#/.NET și WinUI 3 (sau alternativă nativă justificată). Mediul are runtime .NET 10, Windows SDK 10.0.26100 și MSBuild 18.12, dar **nu** are .NET SDK.

## Decizie

- **.NET 10 LTS** (suport până în noiembrie 2028), C# 14.
- **WinUI 3** prin **Windows App SDK 2.7.0** (ultima stabilă publicată).
- MVVM cu `CommunityToolkit.Mvvm`; DI cu `Microsoft.Extensions.Hosting`.
- EF Core 10 + SQLite; QuestPDF pentru PDF.
- MSIX single-project pentru release; build unpackaged pentru development dacă MSIX blochează.
- Engine AI în proces separat (`LectureCompanion.LocalAI`).

## Motive

- .NET 10 LTS evită migrarea anuală și este aliniat cu runtime-ul deja prezent.
- WinUI 3 este cerința explicită și oferă UI nativ modern.
- Separarea engine-ului reduce riscul de crash și permite evoluția modelelor independent.
- EF Core + SQLite sunt mature, cu migrări și suport FTS5.

## Consecințe

- Necesită instalarea **.NET SDK 10.0.404** (sau 10.0.x mai nou) înainte de orice build; `winget install --id Microsoft.DotNet.SDK.10 --exact`. .NET 10 LTS este suportat până la 14 noiembrie 2028.
- Windows App SDK 2.7 trebuie validat cu .NET 10; dacă apare incompatibilitate, se testează 1.8 LTS și se documentează.
- MSIX cere certificat pentru instalare pe alt dispozitiv.
- Nu se folosește WPF/Avalonia fără un ADR nou.

## Alternative

1. **WPF** — matur, dar nu satisface cerința WinUI 3.
2. **Avalonia** — cross-platform, dar nu nativ Windows și fără beneficiu aici.
3. **.NET 11 STS** — suport mai scurt, fără avantaj funcțional.
4. **Engine AI în procesul UI** — respins: un OOM de model ar dărâma aplicația.

## Verificare

- `dotnet --list-sdks` după G1.
- `dotnet build windows/LectureCompanion.slnx` în Faza 1.
- Test MSIX pe o instalare curată în Faza 8.
