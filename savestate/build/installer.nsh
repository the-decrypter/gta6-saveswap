; Stable NSIS identity upgrades the installed Savestate app in place.
; Retire the known per-user Inno installation after Savestate is installed.
!macro customInstall
  SetRegView 64
  ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LarpControl.Windows_is1" "InstallLocation"
  ReadRegStr $1 HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LarpControl.Windows_is1" "Inno Setup: App Path"
  StrCmp $0 "$LOCALAPPDATA\Programs\LARP Control\" legacy_path_ok
  StrCmp $0 "$LOCALAPPDATA\Programs\LARP Control" legacy_path_ok legacy_done
legacy_path_ok:
  StrCmp $1 "$LOCALAPPDATA\Programs\LARP Control" 0 legacy_done
  IfFileExists "$LOCALAPPDATA\Programs\LARP Control\LARP Control.exe" 0 legacy_done
  IfFileExists "$LOCALAPPDATA\Programs\LARP Control\unins000.dat" 0 legacy_done
  IfFileExists "$LOCALAPPDATA\Programs\LARP Control\unins000.exe" 0 legacy_done
  ExecWait '"$LOCALAPPDATA\Programs\LARP Control\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART' $2
legacy_done:
!macroend
