# ADR-007 — .NET 9 temporário no lugar do .NET 10

Status: Aceita (temporária)
Data: 2026-11-25

## Contexto
A especificação define .NET 10 (LTS). A máquina de desenvolvimento tem apenas os SDKs 8.0.404 e 9.0.101.
O desenvolvimento autônomo da F0 não pode instalar SDKs (exige aprovação e privilégios de administrador).

## Decisão
- Implementar a F0 com `net9.0` (C# 13) e pacotes da linha 9.x (EF Core 9, Npgsql 9, ASP.NET Core 9).
- Não usar recursos exclusivos do C# 14 (ex.: `field` keyword, extension members).
- O framework-alvo fica centralizado em `backend/Directory.Build.props` (`<TargetFramework>`), e as versões em `backend/Directory.Packages.props`.

## Consequências / como migrar para .NET 10
1. Instalar o SDK do .NET 10.
2. Em `backend/Directory.Build.props`: `net9.0` → `net10.0`.
3. Em `backend/global.json`: atualizar a versão do SDK.
4. Em `backend/Directory.Packages.props`: subir os pacotes `Microsoft.*`/`Npgsql.*` para 10.x.
5. Rodar `dotnet build` e os testes.
