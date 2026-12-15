@echo off
rem Compila CorbolFile.exe usando il compilatore C# incluso in Windows (.NET Framework 4.x)
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Compilatore csc.exe non trovato.
  exit /b 1
)
cd /d "%~dp0"
rem Traduzioni: ogni lang\*.txt (tranne _template.txt) viene incorporato nell'exe
set LANGRES=
if exist lang for %%F in (lang\*.txt) do if /i not "%%~nF"=="_template" call set LANGRES=%%LANGRES%% /resource:"%%F",CorbolFile.lang.%%~nF.txt
set ICON=
if not exist corbolfile.ico powershell -NoProfile -ExecutionPolicy Bypass -File make-icon.ps1
if exist corbolfile.ico set ICON=/win32icon:corbolfile.ico
rem API di Windows 10/11 (OCR e PDF per la ricerca per significato): metadati WinRT di Windows e la facade System.Runtime
rem del Developer Pack di .NET Framework (serve solo per compilare)
set WINMD=%WINDIR%\System32\WinMetadata
set FACADES=
for %%V in (v4.8.1 v4.8 v4.7.2 v4.7.1 v4.7 v4.6.2 v4.6.1 v4.6 v4.5.2 v4.5.1 v4.5) do if not defined FACADES if exist "%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\%%V\Facades\System.Runtime.dll" set FACADES=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\%%V\Facades
if not defined FACADES (
  echo Manca il .NET Framework Developer Pack ^(Reference Assemblies\...\Facades\System.Runtime.dll^): installalo da https://dotnet.microsoft.com/download/dotnet-framework
  exit /b 1
)
set WINRT=/r:"%WINMD%\Windows.Foundation.winmd" /r:"%WINMD%\Windows.Media.winmd" /r:"%WINMD%\Windows.Graphics.winmd" /r:"%WINMD%\Windows.Storage.winmd" /r:"%WINMD%\Windows.Data.winmd" /r:"%WINMD%\Windows.Globalization.winmd" /r:"%FACADES%\System.Runtime.dll"
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /nowarn:1701 /out:CorbolFile.exe %ICON% ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll ^
  /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll %WINRT% ^
  CorbolFile.cs FilePane.cs Files.cs Shell.cs Preview.cs FileAi.cs Assistant.cs Tools.cs Ai.cs AiLocal.cs Semantic.cs Lang.cs Updater.cs Version.cs CorbolLink.cs CorbolAi.cs CorbolAiForm.cs AiHost.cs Net.cs Share.cs Transfer.cs TransferUi.cs %LANGRES%
if errorlevel 1 (
  echo Compilazione fallita.
  exit /b 1
)
echo Creato CorbolFile.exe
