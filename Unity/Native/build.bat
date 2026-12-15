@echo off
rem SPDX-License-Identifier: MIT
rem Builds the POC 0 C++ comparison DLLs (Phase 1 plan, M6).
rem Usage: build.bat [output folder]   default: ..\Assets\Plugins\x86_64
rem Close the Unity Editor first: it locks a native DLL once loaded.

setlocal
set HERE=%~dp0
set OUT=%~1
if "%OUT%"=="" set OUT=%HERE%..\Assets\Plugins\x86_64
set OBJ=%HERE%build
if not exist "%OUT%" mkdir "%OUT%"
if not exist "%OBJ%" mkdir "%OBJ%"

call "C:\Program Files\Microsoft Visual Studio\18\Community\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
set CLANGCL=%VCINSTALLDIR%Tools\Llvm\x64\bin\clang-cl.exe

set COMMON=/nologo /LD /MT /O2 /arch:AVX2 "%HERE%kernels.cpp"

cl %COMMON% /fp:precise /DSPN_FLAVOR="\"/fp:precise\"" /Fo"%OBJ%\msvc_precise.obj" /Fe"%OUT%\SoundProbeNative.dll" /link /NOIMPLIB /NOEXP || exit /b 1
cl %COMMON% /fp:fast /DSPN_FLAVOR="\"/fp:fast\"" /Fo"%OBJ%\msvc_fast.obj" /Fe"%OUT%\SoundProbeNativeFast.dll" /link /NOIMPLIB /NOEXP || exit /b 1
"%CLANGCL%" %COMMON% /fp:precise /DSPN_FLAVOR="\"/fp:precise\"" /Fo"%OBJ%\clang_precise.obj" /Fe"%OUT%\SoundProbeNativeClang.dll" /link /NOIMPLIB /NOEXP || exit /b 1
"%CLANGCL%" %COMMON% /fp:fast /DSPN_FLAVOR="\"/fp:fast\"" /Fo"%OBJ%\clang_fast.obj" /Fe"%OUT%\SoundProbeNativeClangFast.dll" /link /NOIMPLIB /NOEXP || exit /b 1

echo Built into %OUT%
endlocal
