@echo off
rem Chạy kiểm thử phần tính toán thuần .NET (không cần mở AutoCAD)
dotnet test "%~dp0Tests\MasterCAD.Tests\MasterCAD.Tests.csproj" -c Debug
pause
