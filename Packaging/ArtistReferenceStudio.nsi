Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"

!ifndef APP_DIR
  !error "Pass /DAPP_DIR=path to the publish folder with ArtistReferenceStudio.exe and its DLLs."
!endif
!ifndef OUTPUT_EXE
  !define OUTPUT_EXE "ArtistReferenceStudio-Setup-win-x64.exe"
!endif

Name "Artist Reference Studio"
OutFile "${OUTPUT_EXE}"
InstallDir "$LOCALAPPDATA\Programs\Artist Reference Studio"
InstallDirRegKey HKCU "Software\ArtistReferenceStudio\Setup" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 16
ShowInstDetails show
ShowUninstDetails show
BrandingText "Artist Reference Studio"
!define MUI_ICON "../App/Studio.ico"
VIProductVersion "1.1.7.0"
VIAddVersionKey "ProductName" "Artist Reference Studio"
VIAddVersionKey "FileDescription" "Artist Reference Studio Setup"
VIAddVersionKey "FileVersion" "1.1.7.0"
VIAddVersionKey "LegalCopyright" "Artist Reference Studio"

!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\ArtistReferenceStudio.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Section "Artist Reference Studio"
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  SetOverwrite try
  ClearErrors
  File "${APP_DIR}\ArtistReferenceStudio.exe"
  ${If} ${Errors}
    MessageBox MB_ICONSTOP "Close Artist Reference Studio and try installing again."
    Abort
  ${EndIf}
  ; Native libraries (SkiaSharp, WPF) sit next to the EXE instead of being extracted to %TEMP% at every start.
  File "${APP_DIR}\libSkiaSharp.dll"
  File "${APP_DIR}\D3DCompiler_47_cor3.dll"
  File "${APP_DIR}\PenImc_cor3.dll"
  File "${APP_DIR}\PresentationNative_cor3.dll"
  File "${APP_DIR}\vcruntime140_cor3.dll"
  File "${APP_DIR}\wpfgfx_cor3.dll"
  File "../LEGGIMI.md"
  SetOutPath "$INSTDIR\Legal"
  File "../Legal/*.txt"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortCut "$SMPROGRAMS\Artist Reference Studio.lnk" "$INSTDIR\ArtistReferenceStudio.exe"
  WriteRegStr HKCU "Software\ArtistReferenceStudio\Setup" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\ArtistReferenceStudio" "DisplayName" "Artist Reference Studio"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\ArtistReferenceStudio" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\ArtistReferenceStudio" "DisplayVersion" "1.1.7"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\ArtistReferenceStudio" "DisplayIcon" "$INSTDIR\ArtistReferenceStudio.exe"
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\ArtistReferenceStudio" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\ArtistReferenceStudio" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  ClearErrors
  Delete "$INSTDIR\ArtistReferenceStudio.exe"
  ${If} ${Errors}
    MessageBox MB_ICONSTOP "Close Artist Reference Studio and try uninstalling again."
    Abort
  ${EndIf}
  ; Only the app's own libraries: the folder may contain other files.
  Delete "$INSTDIR\libSkiaSharp.dll"
  Delete "$INSTDIR\D3DCompiler_47_cor3.dll"
  Delete "$INSTDIR\PenImc_cor3.dll"
  Delete "$INSTDIR\PresentationNative_cor3.dll"
  Delete "$INSTDIR\vcruntime140_cor3.dll"
  Delete "$INSTDIR\wpfgfx_cor3.dll"
  Delete "$INSTDIR\Uninstall.exe"
  Delete "$INSTDIR\LEGGIMI.md"
  Delete "$INSTDIR\Legal\SkiaSharp-LICENSE.txt"
  Delete "$INSTDIR\Legal\SkiaSharp-THIRD-PARTY-NOTICES.txt"
  Delete "$INSTDIR\Legal\WindowsDesktop-LICENSE.txt"
  Delete "$INSTDIR\Legal\DotNet-LICENSE.txt"
  Delete "$INSTDIR\Legal\DotNet-THIRD-PARTY-NOTICES.txt"
  RMDir "$INSTDIR\Legal"
  Delete "$SMPROGRAMS\Artist Reference Studio.lnk"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\ArtistReferenceStudio"
  DeleteRegKey HKCU "Software\ArtistReferenceStudio\Setup"
  RMDir "$INSTDIR"
SectionEnd
