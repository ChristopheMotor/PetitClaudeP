@echo off
rem Recompile le petit Claude (fermer d'abord le petit Claude : clic droit, Au revoir)
cd /d "%~dp0"
set WPF=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /codepage:65001 /optimize /out:PetitClaude.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Data.dll /r:Microsoft.VisualBasic.dll /r:Microsoft.CSharp.dll "/r:%WPF%\UIAutomationClient.dll" "/r:%WPF%\UIAutomationTypes.dll" "/r:%WPF%\WindowsBase.dll" *.cs
pause
