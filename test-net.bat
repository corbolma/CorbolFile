@echo off
rem Compila ed esegue i test della rete (tests\NetTests.cs) insieme ai sorgenti dell'app. Non entrano in CorbolFile.exe.
rem   test-net.bat           -> i test
rem   test-net.bat --live    -> anche le cartelle condivise vere (di questo PC e dei PC trovati da CorbolIp, se è aperta)
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Compilatore csc.exe non trovato.
  exit /b 1
)
cd /d "%~dp0"
set WINMD=%WINDIR%\System32\WinMetadata
set FACADES=
for %%V in (v4.8.1 v4.8 v4.7.2 v4.7.1 v4.7 v4.6.2 v4.6.1 v4.6 v4.5.2 v4.5.1 v4.5) do if not defined FACADES if exist "%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\%%V\Facades\System.Runtime.dll" set FACADES=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\%%V\Facades
set WINRT=/r:"%WINMD%\Windows.Foundation.winmd" /r:"%WINMD%\Windows.Media.winmd" /r:"%WINMD%\Windows.Graphics.winmd" /r:"%WINMD%\Windows.Storage.winmd" /r:"%WINMD%\Windows.Data.winmd" /r:"%WINMD%\Windows.Globalization.winmd" /r:"%FACADES%\System.Runtime.dll"
if not exist tests mkdir tests
"%CSC%" /nologo /codepage:65001 /target:exe /nowarn:1701,0162,0168,0169,0219,0414,0649 /out:tests\NetTests.exe /main:CorbolFile.NetTests ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll ^
  /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll %WINRT% ^
  CorbolFile.cs FilePane.cs Files.cs Shell.cs Preview.cs FileAi.cs Assistant.cs Tools.cs Ai.cs AiLocal.cs Semantic.cs Lang.cs Updater.cs Version.cs CorbolLink.cs CorbolAi.cs CorbolAiForm.cs AiHost.cs Net.cs Share.cs Transfer.cs TransferUi.cs ^
  tests\NetTests.cs tests\XferTests.cs
if errorlevel 1 (
  echo Compilazione dei test fallita.
  exit /b 1
)
tests\NetTests.exe %*
