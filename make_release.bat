@echo off
rem Makes release\FxPorter.zip - everything someone else needs to run FX Porter.
cd /d "%~dp0"
set "OAT=%~dp0..\.."
set "BIN=%OAT%\build\bin\Release_x64"
set "REL=%~dp0release\FxPorter"

if not exist FxPorter.exe (
  echo FxPorter.exe not found. Run build.bat first.
  pause & exit /b 1
)
if not exist "%BIN%\Unlinker.exe" (
  echo Unlinker.exe not found in %BIN%. Build OpenAssetTools ^(Release x64^) first.
  pause & exit /b 1
)

if exist "%~dp0release" rmdir /s /q "%~dp0release"
mkdir "%REL%"

rem --- the app ---
copy /y FxPorter.exe "%REL%\" >nul
copy /y README.txt "%REL%\" >nul
copy /y "%BIN%\Unlinker.exe" "%REL%\" >nul
xcopy "%BIN%\raw" "%REL%\raw\" /e /i /q /y >nul
copy /y "%OAT%\LICENSE" "%REL%\LICENSE.txt" >nul

rem --- source (GPL-3.0: the changed OpenAssetTools files must be shared with the modified Unlinker.exe) ---
mkdir "%REL%\source\FxPorter"
for %%F in (FxPorter.cs build.bat make_release.bat logo.png app.ico templates.gdt fx_editor.html README.txt) do if exist "%%F" copy /y "%%F" "%REL%\source\FxPorter\" >nul
call :src src\ObjWriting\Game\T6\Fx\FxDumperT6.h
call :src src\ObjWriting\Game\T6\Fx\FxDumperT6.cpp
call :src src\ObjWriting\Game\T6\ObjWriterT6.cpp
call :src src\ObjWriting\ObjWriting.h
call :src src\ObjWriting\ObjWriting.cpp
call :src src\ObjWriting\Dumping\AbstractAssetDumper.h
call :src src\ObjWriting\Image\ImageDumper.cpp.template
call :src src\ObjImage\Image\PngWriter.h
call :src src\ObjImage\Image\PngWriter.cpp
call :src src\ObjImage.lua
call :src src\ObjLoading\Game\T6\ObjLoaderT6.cpp
call :src src\ObjWriting\XModel\XModelToCommonConverter.cpp.template
call :src src\ObjWriting\XAnim\XAnimDumper.cpp.template
call :src src\Unlinking\UnlinkerArgs.cpp
call :src thirdparty\stb_impl\stb_image_write.cpp
git -C "%OAT%" rev-parse HEAD > "%REL%\source\OpenAssetTools\BASE_COMMIT.txt" 2>nul
(
  echo The Unlinker.exe in this folder is OpenAssetTools ^(GPL-3.0^) with changes by MrLednor.
  echo source\OpenAssetTools holds every changed or added file, in the same folders as in OpenAssetTools.
  echo BASE_COMMIT.txt is the OpenAssetTools commit these changes were made on ^(if git was available^).
  echo To build: get OpenAssetTools at that commit, copy these files over it, run generate.bat, build Release x64.
  echo source\FxPorter is the FX Porter app: double-click build.bat to build it.
) > "%REL%\source\SOURCE.txt"

rem --- zip ---
powershell -NoProfile -Command "Compress-Archive -Path '%REL%' -DestinationPath '%~dp0release\FxPorter.zip' -Force"
if errorlevel 1 (
  echo Zipping failed. The folder release\FxPorter is ready to zip by hand.
) else (
  echo.
  echo Made release\FxPorter.zip
)
pause
exit /b 0

:src
for %%D in ("%REL%\source\OpenAssetTools\%~1") do (
  if not exist "%%~dpD" mkdir "%%~dpD"
  copy /y "%OAT%\%~1" "%%~dpD" >nul
)
exit /b 0
