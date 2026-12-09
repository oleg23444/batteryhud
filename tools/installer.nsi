; Установник Voltglance. Збирається tools/publish.sh; ставить без прав адміністратора.
Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"

!define NAME "Voltglance"
!define EXE "Voltglance.exe"
; Так програма називалась до 1.1: закрити й прибрати ярлики, щоб не лишилось двох.
!define OLDNAME "Заряд пристроїв"
!define OLDEXE "ЗарядПристроїв.exe"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\BatteryHud"
!define RUN "Software\Microsoft\Windows\CurrentVersion\Run"

Name "${NAME}"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\Programs\ZaryadPrystroiv"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "${NAME} ${VERSION}"

VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "FileDescription" "${NAME} — встановлення"
VIAddVersionKey "LegalCopyright" "${NAME}"

!define MUI_ICON "${ICON}"
!define MUI_UNICON "${ICON}"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TEXT "Буде встановлено «${NAME}» ${VERSION}.$\r$\n$\r$\nЯкщо стара версія вже є, вона закриється й заміниться на нову. Налаштування збережуться."
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_FUNCTION StartApp
!define MUI_FINISHPAGE_RUN_TEXT "Запустити «${NAME}»"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Ukrainian"

Function StartApp
  Exec '"$INSTDIR\app\${EXE}" --settings'
FunctionEnd

!macro CloseApp
  ; Спершу просимо програму закритись самій: вона зберігає налаштування. Силою — лише якщо не встигла.
  IfFileExists "$INSTDIR\app\${EXE}" 0 +3
  nsExec::Exec '"$INSTDIR\app\${EXE}" --quit'
  Pop $0
  Sleep 2500
  nsExec::Exec 'taskkill /F /IM "${EXE}"'
  Pop $0
  nsExec::Exec 'taskkill /F /IM "${OLDEXE}"'
  Pop $0
  Delete "$SMPROGRAMS\${OLDNAME}.lnk"
  Delete "$DESKTOP\${OLDNAME}.lnk"
  Sleep 1000
!macroend

Section "Програма" SecMain
  SectionIn RO
  !insertmacro CloseApp
  ; Стару версію прибираємо повністю: чистимо тільки власну підпапку app.
  RMDir /r "$INSTDIR\app"
  SetOutPath "$INSTDIR\app"
  File /r "${PAYLOAD}/*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortCut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\app\${EXE}" "--settings"

  WriteRegStr HKCU "${KEY}" "DisplayName" "${NAME}"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\app\${EXE}"
  WriteRegStr HKCU "${KEY}" "Publisher" "${NAME}"
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${KEY}" "EstimatedSize" "$0"
SectionEnd

Section "Ярлик на робочому столі" SecDesktop
  CreateShortCut "$DESKTOP\${NAME}.lnk" "$INSTDIR\app\${EXE}" "--settings"
SectionEnd

; Тихе встановлення (/S) теж запускає програму.
Function .onInstSuccess
  IfSilent 0 +2
  Exec '"$INSTDIR\app\${EXE}"'
FunctionEnd

Section "Uninstall"
  !insertmacro CloseApp
  Delete "$SMPROGRAMS\${NAME}.lnk"
  Delete "$DESKTOP\${NAME}.lnk"
  DeleteRegValue HKCU "${RUN}" "ZaryadPrystroyiv"
  DeleteRegKey HKCU "${KEY}"
  RMDir /r "$INSTDIR\app"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  MessageBox MB_YESNO|MB_ICONQUESTION "Видалити також ваші налаштування?" /SD IDNO IDNO keep
    Delete "$APPDATA\BatteryHud\config.json"
    Delete "$APPDATA\BatteryHud\config.json.tmp"
    RMDir "$APPDATA\BatteryHud"
  keep:
SectionEnd
