@echo off
setlocal
pushd "%~dp0"
if not defined SteamApps set "SteamApps=E:\Games\Steam\steamapps"
if not defined CSC set "CSC=%~dp0..\RRSS-Continued\Tools\Roslyn\csc.dll"
set "game=%SteamApps%\common\RimWorld"
set "harmony=%SteamApps%\workshop\content\294100\2009463077\1.7\Assemblies\0Harmony.dll"
set "out=Release\VanillaResearchTree\Assemblies"
if not exist "%out%" mkdir "%out%"
set "refs=/reference:Assembly-CSharp.dll,UnityStubs.dll,System.Private.CoreLib.dll,System.Runtime.dll,netstandard.dll,System.Collections.dll,System.Linq.dll,System.Reflection.Emit.ILGeneration.dll,System.Reflection.Emit.Lightweight.dll,System.Reflection.Primitives.dll,System.Runtime.Extensions.dll,System.ObjectModel.dll,System.Threading.dll,System.Collections.Concurrent.dll,System.Text.RegularExpressions.dll"
set "opts=/nologo /target:library /noconfig /nostdlib /deterministic+ /optimize+ /langversion:latest /codepage:65001 /warnaserror+"
dotnet "%CSC%" %opts% /out:"%out%\VanillaResearchLayout.dll" Source\*.cs /lib:"%game%" /reference:"%harmony%" %refs%
if errorlevel 1 goto done
if /I "%1"=="test" dotnet "%CSC%" %opts% /out:"Tests\LayoutProbe.dll" Tests\*.cs /lib:"%game%" /reference:"%harmony%" /reference:"%out%\VanillaResearchLayout.dll" %refs%
:done
set "rc=%errorlevel%"
popd
exit /b %rc%
