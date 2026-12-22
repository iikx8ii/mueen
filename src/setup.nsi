Unicode true
!include MUI2.nsh
!include x64.nsh
!include LogicLib.nsh
Name "مُعين"
OutFile "..\dist\Mueen-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\Mueen"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText " "
!define MUI_ICON "App\app.ico"
!define MUI_UNICON "App\app.ico"
!define MUI_WELCOMEPAGE_TITLE "تثبيت مُعين"
!define MUI_WELCOMEPAGE_TEXT "مساعد للكتابة في الوورد: آيات من المصحف، وأحاديث بمصادرها، وأقوال من المكتبة الشاملة، وتصحيح.$\r$\n$\r$\nاضغط «تثبيت» للبدء."
!define MUI_FINISHPAGE_RUN "$INSTDIR\Mueen.exe"
!define MUI_FINISHPAGE_RUN_TEXT "شغّل مُعين الآن"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Arabic"
!define UN "Software\Microsoft\Windows\CurrentVersion\Uninstall\Mueen"
!define FK "Software\Microsoft\Windows NT\CurrentVersion\Fonts"
Section
  nsExec::Exec 'taskkill /F /IM Mueen.exe'
  Sleep 1200
  SetOutPath "$INSTDIR"
  Delete "$INSTDIR\link.ps1"
  File /r /x *.pdb /x *.Wpf.dll "App\bin\Release\net48\win-x64\*.*"
  SetOutPath "$LOCALAPPDATA\Microsoft\Windows\Fonts"
  SetOverwrite off ; الخط قد يكون مفتوحًا في الوورد عند التحديث
  File "..\fonts\AmiriQuran.ttf"
  SetOverwrite on
  WriteRegStr HKCU "${FK}" "Amiri Quran (TrueType)" "$LOCALAPPDATA\Microsoft\Windows\Fonts\AmiriQuran.ttf"
  System::Call 'gdi32::AddFontResourceW(w "$LOCALAPPDATA\Microsoft\Windows\Fonts\AmiriQuran.ttf")'
  SendMessage 0xffff 0x1D 0 0 /TIMEOUT=1000
  SetOutPath "$INSTDIR"
  File "..\fonts\OFL.txt"
  CreateShortcut "$SMPROGRAMS\مُعين.lnk" "$INSTDIR\Mueen.exe"
  CreateShortcut "$DESKTOP\مُعين.lnk" "$INSTDIR\Mueen.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "${UN}" "DisplayName" "مُعين"
  WriteRegStr HKCU "${UN}" "DisplayIcon" "$INSTDIR\Mueen.exe"
  WriteRegStr HKCU "${UN}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  ${If} ${Silent} ; تحديث من داخل مُعين: يعود إلى العمل بهدوء
    Exec '"$INSTDIR\Mueen.exe" --quiet'
  ${EndIf}
SectionEnd
Section Uninstall
  nsExec::Exec 'taskkill /F /IM Mueen.exe'
  Sleep 400
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Mueen"
  DeleteRegKey HKCU "${UN}"
  Delete "$SMPROGRAMS\مُعين.lnk"
  Delete "$DESKTOP\مُعين.lnk"
  RMDir /r "$INSTDIR"
  RMDir /r "$LOCALAPPDATA\Mueen\voice" ; السماعة نحو جيجابايت
SectionEnd
