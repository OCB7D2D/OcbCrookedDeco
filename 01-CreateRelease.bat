@echo off

SET NAME=OcbCrookedDeco

if not exist build\ (
  mkdir build
)

if exist build\%NAME%\ (
  echo remove existing directory
  rmdir build\%NAME% /S /Q
)

mkdir build\%NAME%

SET VERSION=snapshot

if not "%1"=="" (
  SET VERSION=%1
)

echo create %VERSION%

xcopy *.xml build\%NAME%\
xcopy *.md build\%NAME%\
xcopy *.dll build\%NAME%\
xcopy Config build\%NAME%\Config\ /S
xcopy Resources build\%NAME%\Resources\ /S
xcopy UIAtlases build\%NAME%\UIAtlases\ /S

REM Copy mod specific Settings folder
xcopy settings build\%NAME%\Settings\ /S

cd build
echo Packaging %NAME%-%VERSION%-V3.4.zip
powershell Compress-Archive %NAME% %NAME%-%VERSION%-V3.4.zip -Force
cd ..

SET RV=%ERRORLEVEL%
if not defined CI pause
exit /B %RV%
