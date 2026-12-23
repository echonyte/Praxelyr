; Praxelyr (x86-64 FASM)
; Build: fasm.exe praxelyr.asm praxelyr.exe

format PE64 GUI 6.0
entry start

include 'win64w.inc'
include 'winapi.inc'

; ---------------------------------------------------------------------------
; Code section
; ---------------------------------------------------------------------------
section '.text' code readable executable

start:
  sub rsp, 40 ; align 16-byte stack + 32-byte shadow space

  ; Single-instance check (Local\Praxelyr.SingleInstance)
  invoke RegisterWindowMessageW, szWakeMsgName
  mov [g_WakeMsg], eax
  invoke CreateMutexW, 0, 0, szMutexName
  mov [g_hMutex], rax
  test rax, rax
  jz .already_running
  invoke GetLastError
  cmp eax, ERROR_ALREADY_EXISTS
  je .already_running

  invoke GetModuleHandleW, 0
  mov [g_hInstance], rax
  invoke InitCommonControls

  stdcall IsAdministrator
  mov [g_IsAdmin], eax
  test eax, eax
  jz .not_admin
  stdcall TryEnablePrivilege, szPrivDebug
.not_admin:

  stdcall QueryCpuTopology
  invoke GetSystemInfo, addr g_SysInfo
  mov eax, dword [g_SysInfo + 32] ; dwNumberOfProcessors
  cmp eax, 1
  jge .cpu_min_ok
  mov eax, 1
.cpu_min_ok:
  cmp eax, 64
  jle .cpu_max_ok
  mov eax, 64
.cpu_max_ok:
  mov [g_CpuCount], eax
  stdcall InitConfigPath
  stdcall LoadSettings
  stdcall EnumPowerPlans

  ; Dark brushes & pen
  invoke CreateSolidBrush, CLR_WINDOW_BG
  mov [g_BrWindow], rax
  invoke CreateSolidBrush, CLR_SURFACE_BG
  mov [g_BrSurface], rax
  invoke CreateSolidBrush, CLR_HEADER_BG
  mov [g_BrHeader], rax
  invoke CreateSolidBrush, CLR_CONTROL_BG
  mov [g_BrControl], rax
  invoke CreateSolidBrush, CLR_CONTROL_PRESS
  mov [g_BrPress], rax
  invoke CreateSolidBrush, CLR_ROW_SELECTED
  mov [g_BrSelected], rax
  invoke CreateSolidBrush, CLR_BORDER
  mov [g_BrBorder], rax
  invoke CreateSolidBrush, CLR_BORDER_FOCUS
  mov [g_BrBorderFocus], rax
  invoke CreateSolidBrush, CLR_BAR_FILL
  mov [g_BrBarFill], rax
  invoke CreateSolidBrush, CLR_TEXT_PRIMARY
  mov [g_BrAccent], rax
  invoke CreatePen, PS_SOLID, 2, CLR_TEXT_PRIMARY
  mov [g_PenCheck], rax
  invoke CreatePen, PS_SOLID, 1, CLR_TEXT_PRIMARY
  mov [g_PenChevron], rax

  ; Segoe UI 9pt font (-12 px at 96 DPI)
  invoke CreateFontW, -12, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, szFontName
  mov [g_hFont], rax
  invoke CreateFontW, -12, 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 5, 0, szFontName
  mov [g_hFontBold], rax
  invoke CreateFontW, -11, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, szFontName
  mov [g_hFontSmall], rax

  ; Load embedded Praxelyr.ico
  invoke LoadImageW, [g_hInstance], IDI_APP_ICON, IMAGE_ICON, 32, 32, 0
  mov [g_hIconLarge], rax
  invoke LoadImageW, [g_hInstance], IDI_APP_ICON, IMAGE_ICON, 16, 16, 0
  mov [g_hIconSmall], rax

  ; Register main window class
  mov [g_wc.cbSize], sizeof.WNDCLASSEX
  mov [g_wc.style], CS_HREDRAW or CS_VREDRAW
  lea rax, [MainWndProc]
  mov [g_wc.lpfnWndProc], rax
  mov rax, [g_hInstance]
  mov [g_wc.hInstance], rax
  mov rax, [g_hIconLarge]
  mov [g_wc.hIcon], rax
  mov rax, [g_hIconSmall]
  mov [g_wc.hIconSm], rax
  invoke LoadCursorW, 0, IDC_ARROW
  mov [g_wc.hCursor], rax
  mov rax, [g_BrWindow]
  mov [g_wc.hbrBackground], rax
  lea rax, [szMainClass]
  mov [g_wc.lpszClassName], rax
  invoke RegisterClassExW, addr g_wc

  ; Register picker window class
  mov [g_wcPick.cbSize], sizeof.WNDCLASSEX
  mov [g_wcPick.style], CS_HREDRAW or CS_VREDRAW
  lea rax, [PickerWndProc]
  mov [g_wcPick.lpfnWndProc], rax
  mov rax, [g_hInstance]
  mov [g_wcPick.hInstance], rax
  mov rax, [g_hIconSmall]
  mov [g_wcPick.hIconSm], rax
  invoke LoadCursorW, 0, IDC_ARROW
  mov [g_wcPick.hCursor], rax
  mov rax, [g_BrWindow]
  mov [g_wcPick.hbrBackground], rax
  lea rax, [szPickClass]
  mov [g_wcPick.lpszClassName], rax
  invoke RegisterClassExW, addr g_wcPick

  ; Register affinity window class
  mov [g_wcAff.cbSize], sizeof.WNDCLASSEX
  mov [g_wcAff.style], CS_HREDRAW or CS_VREDRAW
  lea rax, [AffinityWndProc]
  mov [g_wcAff.lpfnWndProc], rax
  mov rax, [g_hInstance]
  mov [g_wcAff.hInstance], rax
  mov rax, [g_hIconSmall]
  mov [g_wcAff.hIconSm], rax
  invoke LoadCursorW, 0, IDC_ARROW
  mov [g_wcAff.hCursor], rax
  mov rax, [g_BrWindow]
  mov [g_wcAff.hbrBackground], rax
  lea rax, [szAffClass]
  mov [g_wcAff.lpszClassName], rax
  invoke RegisterClassExW, addr g_wcAff

  ; Create main window centered
  invoke GetSystemMetrics, SM_CXSCREEN
  sub eax, 780
  shr eax, 1
  mov r12d, eax
  invoke GetSystemMetrics, SM_CYSCREEN
  sub eax, 560
  shr eax, 1
  mov r13d, eax

  invoke CreateWindowExW, 0, szMainClass, szAppName, \
    WS_OVERLAPPEDWINDOW and not WS_MAXIMIZEBOX and not WS_THICKFRAME, \
    r12d, r13d, 796, 599, 0, 0, [g_hInstance], 0
  mov [g_hMain], rax
  test rax, rax
  jz .exit

  ; Apply DWM dark titlebar & UIPI wake filter
  stdcall ApplyDarkChrome, [g_hMain]
  cmp [g_WakeMsg], 0
  je .no_wake_filter
  invoke ChangeWindowMessageFilterEx, [g_hMain], [g_WakeMsg], MSGFLT_ALLOW, 0
.no_wake_filter:

  ; Install instant Alt-Tab WinEventHook
  lea rax, [WinEventProc]
  invoke SetWinEventHook, EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, rax, 0, 0, WINEVENT_OUTOFCONTEXT or WINEVENT_SKIPOWNPROCESS
  mov [g_hWinEvent], rax

  ; Add tray icon
  stdcall AddTrayIcon, [g_hMain]

  stdcall HasMinimizedArg
  test eax, eax
  jnz .start_hidden
  invoke ShowWindow, [g_hMain], SW_SHOW
  invoke UpdateWindow, [g_hMain]
.start_hidden:

  ; Initial refresh + 2-second timer
  stdcall RefreshAllState, 0
  invoke SetTimer, [g_hMain], ID_TIMER_REFRESH, 2000, 0

.msg_loop:
  invoke GetMessageW, addr g_msg, 0, 0, 0
  test eax, eax
  jle .cleanup
  invoke TranslateMessage, addr g_msg
  invoke DispatchMessageW, addr g_msg
  jmp .msg_loop

.cleanup:
  stdcall CpuGuardReleaseAll
  cmp [g_hWinEvent], 0
  je .no_unhook
  invoke UnhookWinEvent, [g_hWinEvent]
.no_unhook:
  cmp [g_CalmSwitchedPower], 0
  je .no_calm_restore
  invoke PowerSetActiveScheme, 0, addr g_PrevPowerScheme
  mov [g_CalmSwitchedPower], 0
.no_calm_restore:
  stdcall RemoveTrayIcon
  stdcall SetKeepAwake, 0
  cmp [g_hMutex], 0
  je .exit
  invoke CloseHandle, [g_hMutex]
.exit:
  invoke ExitProcess, 0

.already_running:
  invoke AllowSetForegroundWindow, ASFW_ANY
  cmp [g_WakeMsg], 0
  je .exit
  invoke PostMessageW, HWND_BROADCAST, [g_WakeMsg], 0, 0
  jmp .exit

; ---------------------------------------------------------------------------
; WinEventHook callback (instant Alt-Tab wake)
; ---------------------------------------------------------------------------
proc WinEventProc, hHook, evtType, hwnd, idObj, idChild, dwThread, dwTime
  locals
    fgPid dd ?
  endl
  mov [hHook], rcx
  mov [evtType], rdx
  mov [hwnd], r8
  mov [idObj], r9
  cmp [g_Paused], 0
  jne .done
  cmp [g_CpuGuardEnabled], 0
  jne .active
  cmp [g_CalmActive], 0
  je .done
.active:
  mov rcx, [hwnd]
  test rcx, rcx
  jz .done
  mov [fgPid], 0
  invoke GetWindowThreadProcessId, rcx, addr fgPid
  cmp [fgPid], 0
  je .done
  stdcall CpuGuardReleasePid, [fgPid]
.done:
  ret
endp

; ---------------------------------------------------------------------------
; DWM dark chrome helper
; ---------------------------------------------------------------------------
proc ApplyDarkChrome, hwnd
  locals
    val dd ?
  endl
  mov [hwnd], rcx
  mov [val], 1
  lea r8, [val]
  invoke DwmSetWindowAttribute, [hwnd], DWMWA_USE_IMMERSIVE_DARK_MODE, r8, 4
  test eax, eax
  jz .colors
  lea r8, [val]
  invoke DwmSetWindowAttribute, [hwnd], DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, r8, 4
.colors:
  mov [val], CLR_WINDOW_BG
  lea r8, [val]
  invoke DwmSetWindowAttribute, [hwnd], DWMWA_CAPTION_COLOR, r8, 4
  mov [val], CLR_TEXT_PRIMARY
  lea r8, [val]
  invoke DwmSetWindowAttribute, [hwnd], DWMWA_TEXT_COLOR, r8, 4
  mov [val], CLR_BORDER
  lea r8, [val]
  invoke DwmSetWindowAttribute, [hwnd], DWMWA_BORDER_COLOR, r8, 4
  ret
endp

; ---------------------------------------------------------------------------
; Tray icon helpers
; ---------------------------------------------------------------------------
proc AddTrayIcon, hwnd
  mov [hwnd], rcx
  mov [g_nid.cbSize], sizeof.NOTIFYICONDATAW_MIN
  mov rax, [hwnd]
  mov [g_nid.hWnd], rax
  mov [g_nid.uID], 1
  mov [g_nid.uFlags], NIF_MESSAGE or NIF_ICON or NIF_TIP
  mov [g_nid.uCallbackMessage], WM_TRAYICON
  mov rax, [g_hIconSmall]
  mov [g_nid.hIcon], rax
  invoke lstrcpyW, addr g_nid.szTip, szAppName
  invoke Shell_NotifyIconW, NIM_ADD, addr g_nid
  ret
endp

proc RemoveTrayIcon
  invoke Shell_NotifyIconW, NIM_DELETE, addr g_nid
  ret
endp

proc ShowTrayMenu, hwnd
  locals
    pt    POINT
    hMenu dq ?
    flags dd ?
  endl
  mov [hwnd], rcx
  invoke GetCursorPos, addr pt
  invoke CreatePopupMenu
  mov [hMenu], rax
  invoke AppendMenuW, [hMenu], MF_STRING, IDM_TRAY_OPEN, szMenuOpen
  invoke AppendMenuW, [hMenu], MF_STRING, IDM_TRAY_CLEAN_ALL, szMenuCleanAll
  mov [flags], MF_STRING
  cmp [g_CalmActive], 0
  je .no_calm
  or [flags], MF_CHECKED
.no_calm:
  invoke AppendMenuW, [hMenu], [flags], IDM_TRAY_CALM, szMenuCalm
  mov [flags], MF_STRING
  cmp [g_Paused], 0
  je .no_pause
  or [flags], MF_CHECKED
.no_pause:
  invoke AppendMenuW, [hMenu], [flags], IDM_TRAY_PAUSE, szMenuPause
  invoke AppendMenuW, [hMenu], MF_SEPARATOR, 0, 0
  invoke AppendMenuW, [hMenu], MF_STRING, IDM_TRAY_EXIT, szMenuExit
  invoke SetForegroundWindow, [hwnd]
  invoke TrackPopupMenu, [hMenu], TPM_RIGHTBUTTON, [pt.x], [pt.y], 0, [hwnd], 0
  invoke DestroyMenu, [hMenu]
  ret
endp

; ---------------------------------------------------------------------------
; CreateChild helper
; ---------------------------------------------------------------------------
proc MakeCtrl uses rbx, lpClass, lpText, style, x, y, w, h, id, hwndParent, hFont
  mov [lpClass], rcx
  mov [lpText], rdx
  mov [style], r8
  mov [x], r9
  invoke CreateWindowExW, 0, [lpClass], [lpText], [style], [x], [y], [w], [h], [hwndParent], [id], [g_hInstance], 0
  mov rbx, rax
  test rax, rax
  jz .done
  invoke SendMessageW, rbx, WM_SETFONT, [hFont], 1
  invoke lstrcmpiW, [lpClass], szClsCombo
  test eax, eax
  jz .combo_theme
  invoke SetWindowTheme, rbx, szDarkTheme, 0
  jmp .done
.combo_theme:
  invoke SetWindowTheme, rbx, szDarkCombo, 0
  invoke SetWindowLongPtrW, rbx, GWLP_WNDPROC, DarkComboWndProc
  cmp [g_OrigComboProc], 0
  jne .done
  mov [g_OrigComboProc], rax
.done:
  mov rax, rbx
  ret
endp

; ---------------------------------------------------------------------------
; Build main window controls
; ---------------------------------------------------------------------------
proc BuildMainControls uses rbx, hwnd
  mov [hwnd], rcx
  ; Left pane: Applications header + list + bottom buttons
  stdcall MakeCtrl, szClsStatic, szHdrApps, WS_CHILD or WS_VISIBLE or SS_LEFT, 22, 16, 250, 20, IDC_LBL_HDR_APPS, [hwnd], [g_hFontBold]
  stdcall MakeCtrl, szClsListBox, szEmpty, WS_CHILD or WS_VISIBLE or WS_VSCROLL or LBS_NOTIFY or LBS_NOINTEGRALHEIGHT, 13, 39, 268, 462, IDC_APP_LIST, [hwnd], [g_hFont]
  mov [g_hAppList], rax
  stdcall MakeCtrl, szClsButton, szBtnAddProc, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 13, 504, 102, 28, IDC_BTN_ADD_PROC, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsButton, szBtnAddFile, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 116, 504, 88, 28, IDC_BTN_ADD_FILE, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsButton, szBtnRemove, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 205, 504, 76, 28, IDC_BTN_REMOVE, [hwnd], [g_hFont]

  ; Right pane: Application card
  stdcall MakeCtrl, szClsStatic, szHdrApp, WS_CHILD or WS_VISIBLE, 306, 16, 452, 20, IDC_LBL_DETAIL_HDR, [hwnd], [g_hFontBold]
  mov [g_hLblDetailHdr], rax
  stdcall MakeCtrl, szClsStatic, szLblStatus, WS_CHILD or WS_VISIBLE, 306, 44, 68, 20, IDC_LBL_KEY_1, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsStatic, szDash, WS_CHILD or WS_VISIBLE, 376, 44, 382, 20, IDC_LBL_STATUS_VAL, [hwnd], [g_hFont]
  mov [g_hLblStatus], rax
  stdcall MakeCtrl, szClsStatic, szLblPid, WS_CHILD or WS_VISIBLE, 306, 66, 68, 20, IDC_LBL_KEY_2, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsStatic, szDash, WS_CHILD or WS_VISIBLE, 376, 66, 382, 20, IDC_LBL_PID_VAL, [hwnd], [g_hFont]
  mov [g_hLblPid], rax
  stdcall MakeCtrl, szClsStatic, szLblMem, WS_CHILD or WS_VISIBLE, 306, 88, 68, 20, IDC_LBL_KEY_3, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsStatic, szDash, WS_CHILD or WS_VISIBLE, 376, 88, 382, 20, IDC_LBL_MEM_VAL, [hwnd], [g_hFont]
  mov [g_hLblMem], rax
  stdcall MakeCtrl, szClsStatic, szLblPath, WS_CHILD or WS_VISIBLE, 306, 110, 68, 20, IDC_LBL_KEY_4, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsStatic, szDash, WS_CHILD or WS_VISIBLE or SS_PATHELLIPSIS, 376, 110, 382, 20, IDC_LBL_PATH_VAL, [hwnd], [g_hFont]
  mov [g_hLblPath], rax

  stdcall MakeCtrl, szClsStatic, szLblPrio, WS_CHILD or WS_VISIBLE, 306, 142, 68, 24, IDC_LBL_KEY_5, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsCombo, szEmpty, WS_CHILD or WS_VISIBLE or CBS_DROPDOWNLIST or CBS_OWNERDRAWFIXED or CBS_HASSTRINGS, 376, 140, 232, 180, IDC_CMB_PRIORITY, [hwnd], [g_hFont]
  mov [g_hCmbPrio], rax
  invoke SendMessageW, [g_hCmbPrio], CB_ADDSTRING, 0, szPrioIdle
  invoke SendMessageW, [g_hCmbPrio], CB_ADDSTRING, 0, szPrioBelow
  invoke SendMessageW, [g_hCmbPrio], CB_ADDSTRING, 0, szPrioNormal
  invoke SendMessageW, [g_hCmbPrio], CB_ADDSTRING, 0, szPrioAbove
  invoke SendMessageW, [g_hCmbPrio], CB_ADDSTRING, 0, szPrioHigh
  invoke SendMessageW, [g_hCmbPrio], CB_SETCURSEL, 2, 0
  stdcall MakeCtrl, szClsButton, szBtnApply, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 616, 140, 70, 24, IDC_BTN_APPLY, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsButton, szBtnClean, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 692, 140, 66, 24, IDC_BTN_CLEAN_APP, [hwnd], [g_hFont]

  stdcall MakeCtrl, szClsStatic, szLblIo, WS_CHILD or WS_VISIBLE, 306, 174, 68, 24, IDC_LBL_KEY_6, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsCombo, szEmpty, WS_CHILD or WS_VISIBLE or CBS_DROPDOWNLIST or CBS_OWNERDRAWFIXED or CBS_HASSTRINGS, 376, 172, 232, 160, IDC_CMB_IO, [hwnd], [g_hFont]
  mov [g_hCmbIo], rax
  invoke SendMessageW, [g_hCmbIo], CB_ADDSTRING, 0, szIoVeryLow
  invoke SendMessageW, [g_hCmbIo], CB_ADDSTRING, 0, szIoLow
  invoke SendMessageW, [g_hCmbIo], CB_ADDSTRING, 0, szIoNormal
  invoke SendMessageW, [g_hCmbIo], CB_ADDSTRING, 0, szIoHigh
  invoke SendMessageW, [g_hCmbIo], CB_SETCURSEL, 2, 0
  stdcall MakeCtrl, szClsButton, szChkEco, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 618, 172, 140, 22, IDC_CHK_ECO, [hwnd], [g_hFont]
  mov [g_hChkEco], rax

  stdcall MakeCtrl, szClsStatic, szLblAff, WS_CHILD or WS_VISIBLE, 306, 206, 68, 22, IDC_LBL_KEY_7, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsStatic, szAll, WS_CHILD or WS_VISIBLE, 376, 206, 318, 22, IDC_LBL_AFFINITY_VAL, [hwnd], [g_hFont]
  mov [g_hLblAff], rax
  stdcall MakeCtrl, szClsButton, szBtnSet, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 702, 203, 56, 24, IDC_BTN_AFFINITY, [hwnd], [g_hFont]

  stdcall MakeCtrl, szClsStatic, szLblMaxRam, WS_CHILD or WS_VISIBLE, 306, 238, 68, 24, IDC_LBL_KEY_8, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsCombo, szEmpty, WS_CHILD or WS_VISIBLE or CBS_DROPDOWNLIST or CBS_OWNERDRAWFIXED or CBS_HASSTRINGS, 376, 236, 232, 180, IDC_CMB_MAX_RAM, [hwnd], [g_hFont]
  mov [g_hCmbMaxRam], rax
  invoke SendMessageW, [g_hCmbMaxRam], CB_ADDSTRING, 0, szRamOff
  invoke SendMessageW, [g_hCmbMaxRam], CB_ADDSTRING, 0, szRam256
  invoke SendMessageW, [g_hCmbMaxRam], CB_ADDSTRING, 0, szRam512
  invoke SendMessageW, [g_hCmbMaxRam], CB_ADDSTRING, 0, szRam1G
  invoke SendMessageW, [g_hCmbMaxRam], CB_ADDSTRING, 0, szRam2G
  invoke SendMessageW, [g_hCmbMaxRam], CB_ADDSTRING, 0, szRam4G
  invoke SendMessageW, [g_hCmbMaxRam], CB_SETCURSEL, 0, 0
  stdcall MakeCtrl, szClsButton, szChkAwake, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 618, 236, 140, 22, IDC_CHK_KEEP_AWAKE, [hwnd], [g_hFont]
  mov [g_hChkAwake], rax

  ; Right pane: System card
  stdcall MakeCtrl, szClsStatic, szHdrSys, WS_CHILD or WS_VISIBLE, 306, 290, 452, 20, IDC_LBL_HDR_SYS, [hwnd], [g_hFontBold]
  stdcall MakeCtrl, szClsStatic, szLblMem, WS_CHILD or WS_VISIBLE, 306, 318, 68, 20, IDC_LBL_KEY_9, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsStatic, szDash, WS_CHILD or WS_VISIBLE, 376, 318, 382, 20, IDC_LBL_SYS_MEM, [hwnd], [g_hFont]
  mov [g_hLblSysMem], rax

  ; Clean all RAM row (aligned 254px left column + 12px gap + right column)
  stdcall MakeCtrl, szClsButton, szBtnCleanAll, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 306, 360, 254, 26, IDC_BTN_CLEAN_ALL, [hwnd], [g_hFont]
  stdcall MakeCtrl, szClsStatic, szHintTrim, WS_CHILD or WS_VISIBLE, 572, 364, 186, 20, IDC_LBL_HINT_1, [hwnd], [g_hFont]

  ; Auto-clean row
  stdcall MakeCtrl, szClsButton, szChkAutoTrim, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 306, 396, 184, 22, IDC_CHK_AUTO_TRIM, [hwnd], [g_hFont]
  mov [g_hChkAutoTrim], rax
  stdcall MakeCtrl, szClsCombo, szEmpty, WS_CHILD or WS_VISIBLE or CBS_DROPDOWNLIST or CBS_OWNERDRAWFIXED or CBS_HASSTRINGS, 492, 394, 68, 160, IDC_CMB_THRESHOLD, [hwnd], [g_hFont]
  mov [g_hCmbThreshold], rax
  invoke SendMessageW, [g_hCmbThreshold], CB_ADDSTRING, 0, szPct70
  invoke SendMessageW, [g_hCmbThreshold], CB_ADDSTRING, 0, szPct80
  invoke SendMessageW, [g_hCmbThreshold], CB_ADDSTRING, 0, szPct85
  invoke SendMessageW, [g_hCmbThreshold], CB_ADDSTRING, 0, szPct90
  mov eax, [g_AutoTrimThreshold]
  cmp eax, 70
  je .thr_0
  cmp eax, 80
  je .thr_1
  cmp eax, 90
  je .thr_3
  mov r8d, 2
  jmp .thr_set
.thr_0:
  xor r8d, r8d
  jmp .thr_set
.thr_1:
  mov r8d, 1
  jmp .thr_set
.thr_3:
  mov r8d, 3
.thr_set:
  invoke SendMessageW, [g_hCmbThreshold], CB_SETCURSEL, r8d, 0

  ; Power plan row
  stdcall MakeCtrl, szClsCombo, szEmpty, WS_CHILD or WS_VISIBLE or CBS_DROPDOWNLIST or CBS_OWNERDRAWFIXED or CBS_HASSTRINGS, 306, 428, 254, 180, IDC_CMB_POWER, [hwnd], [g_hFont]
  mov [g_hCmbPower], rax
  stdcall MakeCtrl, szClsStatic, szHintPower, WS_CHILD or WS_VISIBLE, 572, 432, 186, 20, IDC_LBL_HINT_2, [hwnd], [g_hFont]

  ; CPU guard + Calm mode row
  stdcall MakeCtrl, szClsButton, szChkGuard, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 306, 464, 126, 22, IDC_CHK_CPU_GUARD, [hwnd], [g_hFont]
  mov [g_hChkGuard], rax
  stdcall MakeCtrl, szClsButton, szChkCalm, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 434, 464, 126, 22, IDC_CHK_CALM, [hwnd], [g_hFont]
  mov [g_hChkCalm], rax
  stdcall MakeCtrl, szClsStatic, szEmpty, WS_CHILD or WS_VISIBLE, 572, 464, 186, 22, IDC_LBL_MODE_HINT, [hwnd], [g_hFont]
  mov [g_hLblModeHint], rax

  ; Footer row: Start with Windows + Run as admin
  stdcall MakeCtrl, szClsButton, szChkStartup, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 306, 496, 254, 22, IDC_CHK_STARTUP, [hwnd], [g_hFont]
  mov [g_hChkStartup], rax
  stdcall IsStartupEnabled
  mov [g_StartupEnabled], eax
  cmp [g_IsAdmin], 0
  jne .no_admin_btn
  stdcall MakeCtrl, szClsButton, szBtnAdmin, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 572, 494, 126, 26, IDC_BTN_ADMIN, [hwnd], [g_hFont]
.no_admin_btn:

  ; Status bar
  stdcall MakeCtrl, szClsStatic, szReady, WS_CHILD or WS_VISIBLE, 12, 538, 520, 20, IDC_LBL_STATUSBAR, [hwnd], [g_hFont]
  mov [g_hLblStatusBar], rax
  stdcall MakeCtrl, szClsStatic, szEmpty, WS_CHILD or WS_VISIBLE or SS_RIGHT, 540, 538, 224, 20, IDC_LBL_SUMMARY, [hwnd], [g_hFont]
  mov [g_hLblSummary], rax

  stdcall PopulatePowerCombo
  stdcall RebuildAppList
  ret
endp

proc PopulatePowerCombo uses rbx
  locals
    idx dd ?
  endl
  invoke SendMessageW, [g_hCmbPower], CB_RESETCONTENT, 0, 0
  mov [idx], 0
.loop:
  mov eax, [idx]
  cmp eax, [g_PowerPlanCount]
  jae .sel
  imul rbx, rax, sizeof.POWER_PLAN_ITEM
  lea rbx, [g_PowerPlans + rbx + POWER_PLAN_ITEM.Name]
  invoke SendMessageW, [g_hCmbPower], CB_ADDSTRING, 0, rbx
  inc [idx]
  jmp .loop
.sel:
  cmp [g_ActivePlanIdx], 0
  jl .done
  invoke SendMessageW, [g_hCmbPower], CB_SETCURSEL, [g_ActivePlanIdx], 0
.done:
  ret
endp

proc RebuildAppList uses rbx
  locals
    idx dd ?
    sel dd ?
  endl
  invoke SendMessageW, [g_hAppList], LB_GETCURSEL, 0, 0
  mov [sel], eax
  invoke SendMessageW, [g_hAppList], LB_RESETCONTENT, 0, 0
  mov [idx], 0
.loop:
  mov eax, [idx]
  cmp eax, [g_AppCount]
  jae .restore
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx + TRACKED_APP.Name]
  invoke SendMessageW, [g_hAppList], LB_ADDSTRING, 0, rbx
  inc [idx]
  jmp .loop
.restore:
  cmp [g_AppCount], 0
  je .summary
  cmp [sel], 0
  jge .check_sel
  mov [sel], 0
.check_sel:
  mov eax, [sel]
  cmp eax, [g_AppCount]
  jb .set_sel
  mov eax, [g_AppCount]
  dec eax
.set_sel:
  invoke SendMessageW, [g_hAppList], LB_SETCURSEL, eax, 0
.summary:
  stdcall UpdateSummaryLabel
  stdcall UpdateSelectionUI, 1
  ret
endp

proc UpdateSummaryLabel
  locals
    buf   rw 96
    pRole dq ?
    pRate dq ?
  endl
  mov rax, szRoleStd
  cmp [g_IsAdmin], 0
  je .fmt_role
  mov rax, szRoleAdm
.fmt_role:
  mov [pRole], rax
  mov rax, szRate2s
  cmp [g_Paused], 0
  je .fmt_rate
  mov rax, szRatePaused
.fmt_rate:
  mov [pRate], rax
  invoke wsprintfW, addr buf, szSummaryFmt, [pRole], [g_AppCount], [pRate]
  invoke SetWindowTextW, [g_hLblSummary], addr buf
  ret
endp

proc UpdateSelectionUI uses rbx, syncControls
  locals
    idx   dd ?
    pApp  dq ?
    buf   rw 128
  endl
  mov [syncControls], rcx
  invoke SendMessageW, [g_hAppList], LB_GETCURSEL, 0, 0
  cmp eax, -1
  je .none
  cmp eax, [g_AppCount]
  jae .none
  mov [idx], eax
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  mov [pApp], rbx

  ; Header
  lea rcx, [buf]
  lea rdx, [szAppHdrFmt]
  lea r8, [rbx + TRACKED_APP.Name]
  invoke wsprintfW, rcx, rdx, r8
  invoke SetWindowTextW, [g_hLblDetailHdr], addr buf

  mov rbx, [pApp]
  cmp [rbx + TRACKED_APP.IsRunning], 0
  je .not_running

  cmp [rbx + TRACKED_APP.AccessDenied], 0
  je .running_ok
  invoke SetWindowTextW, [g_hLblStatus], szStDenied
  jmp .pid_mem
.running_ok:
  invoke SetWindowTextW, [g_hLblStatus], szStRunning
.pid_mem:
  lea rcx, [buf]
  lea rdx, [szFmtU]
  mov r8d, [rbx + TRACKED_APP.FirstPid]
  invoke wsprintfW, rcx, rdx, r8d
  invoke SetWindowTextW, [g_hLblPid], addr buf

  ; Format memory in MB
  mov rax, [rbx + TRACKED_APP.WorkingSet]
  shr rax, 20
  lea rcx, [buf]
  lea rdx, [szFmtMb]
  mov r8, rax
  invoke wsprintfW, rcx, rdx, r8
  invoke SetWindowTextW, [g_hLblMem], addr buf
  jmp .path

.not_running:
  invoke SetWindowTextW, [g_hLblStatus], szStNotRunning
  invoke SetWindowTextW, [g_hLblPid], szDash
  invoke SetWindowTextW, [g_hLblMem], szDash

.path:
  mov rbx, [pApp]
  cmp word [rbx + TRACKED_APP.Path], 0
  je .no_path
  lea rdx, [rbx + TRACKED_APP.Path]
  invoke SetWindowTextW, [g_hLblPath], rdx
  jmp .sync
.no_path:
  invoke SetWindowTextW, [g_hLblPath], szByName

.sync:
  mov rax, [syncControls]
  test eax, eax
  je .done
  mov rbx, [pApp]
  invoke SendMessageW, [g_hCmbPrio], CB_SETCURSEL, [rbx + TRACKED_APP.Priority], 0
  invoke SendMessageW, [g_hCmbIo], CB_SETCURSEL, [rbx + TRACKED_APP.IoPriority], 0
  mov eax, [rbx + TRACKED_APP.EfficiencyMode]
  mov [g_ChkEcoState], eax
  invoke InvalidateRect, [g_hChkEco], 0, 0
  mov eax, [rbx + TRACKED_APP.PreventSleep]
  mov [g_ChkAwakeState], eax
  invoke InvalidateRect, [g_hChkAwake], 0, 0
  stdcall MaxRamMbToIndex, [rbx + TRACKED_APP.AutoTrimMb]
  invoke SendMessageW, [g_hCmbMaxRam], CB_SETCURSEL, eax, 0
  mov rbx, [pApp]
  mov rax, [rbx + TRACKED_APP.AffinityMask]
  test rax, rax
  jnz .aff_custom
  invoke SetWindowTextW, [g_hLblAff], szAll
  jmp .done
.aff_custom:
  lea rcx, [buf]
  lea rdx, [szFmtHex]
  mov r8, rax
  invoke wsprintfW, rcx, rdx, r8
  invoke SetWindowTextW, [g_hLblAff], addr buf
  jmp .done

.none:
  invoke SetWindowTextW, [g_hLblDetailHdr], szHdrApp
  invoke SetWindowTextW, [g_hLblStatus], szDash
  invoke SetWindowTextW, [g_hLblPid], szDash
  invoke SetWindowTextW, [g_hLblMem], szDash
  invoke SetWindowTextW, [g_hLblPath], szDash
  invoke SetWindowTextW, [g_hLblAff], szDash
.done:
  ret
endp

; ---------------------------------------------------------------------------
; Snapshot & tuning refresh loop (2s timer)
; ---------------------------------------------------------------------------
proc RefreshAllState uses rbx rsi rdi, resetWhenDefault
  locals
    ms         MEMORYSTATUSEX
    hSnap      dq ?
    pe         PROCESSENTRY32W
    i          dd ?
    pApp       dq ?
    pathBuf    rw 260
    privWs     dq ?
    usedBytes  dq ?
    usedPct    dd ?
    availMb    dq ?
    totalMb    dq ?
    buf        rw 128
    wantAwake  dd ?
    nowTick    dq ?
    limitBytes dq ?
  endl
  mov [resetWhenDefault], rcx
  ; Update system memory
  stdcall TryGetMemoryStatus, addr ms
  test eax, eax
  jz .clear_apps
  mov rax, [ms.ullTotalPhys]
  mov rcx, [ms.ullAvailPhys]
  mov [totalMb], rax
  shr [totalMb], 20
  mov [availMb], rcx
  shr [availMb], 20
  mov rdx, rax
  sub rdx, rcx
  mov [usedBytes], rdx
  imul rdx, 100
  mov rcx, [ms.ullTotalPhys]
  test rcx, rcx
  jz .mem_zero
  mov rax, rdx
  xor edx, edx
  div rcx
  mov [usedPct], eax
  jmp .mem_fmt
.mem_zero:
  mov [usedPct], 0
.mem_fmt:
  mov eax, [usedPct]
  mov [g_MemPercent], eax
  invoke InvalidateRect, [g_hMain], addr g_MemBarRect, 0
  invoke wsprintfW, addr buf, szSysMemFmt, [availMb], [totalMb], [usedPct]
  invoke SetWindowTextW, [g_hLblSysMem], addr buf

  ; Reset tracked runtime stats
.clear_apps:
  mov [i], 0
.clr_loop:
  mov eax, [i]
  cmp eax, [g_AppCount]
  jae .snap
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  mov [rbx + TRACKED_APP.IsRunning], 0
  mov [rbx + TRACKED_APP.FirstPid], 0
  mov [rbx + TRACKED_APP.PidCount], 0
  mov [rbx + TRACKED_APP.AccessDenied], 0
  mov [rbx + TRACKED_APP.WorkingSet], 0
  inc [i]
  jmp .clr_loop

.snap:
  cmp [g_AppCount], 0
  je .post_snap
  invoke CreateToolhelp32Snapshot, TH32CS_SNAPPROCESS, 0
  cmp rax, -1
  je .post_snap
  mov [hSnap], rax
  mov [pe.dwSize], sizeof.PROCESSENTRY32W
  invoke Process32FirstW, [hSnap], addr pe
  test eax, eax
  jz .close_snap

.proc_loop:
  mov eax, [pe.th32ProcessID]
  cmp eax, 0
  je .next_proc
  cmp eax, 4
  je .next_proc

  mov [i], 0
.app_loop:
  mov eax, [i]
  cmp eax, [g_AppCount]
  jae .next_proc
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  mov [pApp], rbx

  ; Match executable filename (case-insensitive)
  lea rdx, [rbx + TRACKED_APP.Name]
  invoke lstrcmpiW, addr pe.szExeFile, rdx
  test eax, eax
  jz .matched
  inc [i]
  jmp .app_loop

.matched:
  stdcall TryQueryProcessBasics, [pe.th32ProcessID], addr pathBuf, 260, addr privWs
  mov rbx, [pApp]
  mov [rbx + TRACKED_APP.IsRunning], 1
  cmp [rbx + TRACKED_APP.FirstPid], 0
  jne .add_count
  mov eax, [pe.th32ProcessID]
  mov [rbx + TRACKED_APP.FirstPid], eax
.add_count:
  inc [rbx + TRACKED_APP.PidCount]
  mov rax, [privWs]
  add [rbx + TRACKED_APP.WorkingSet], rax

  cmp [g_Paused], 0
  jne .next_proc
  stdcall ApplyTuningToPid, [pe.th32ProcessID], rbx, [resetWhenDefault]
  test eax, eax
  jz .check_max_ram
  mov rbx, [pApp]
  mov [rbx + TRACKED_APP.AccessDenied], 1
.check_max_ram:
  mov rbx, [pApp]
  mov eax, [rbx + TRACKED_APP.AutoTrimMb]
  test eax, eax
  jz .next_proc
  shl rax, 20
  mov [limitBytes], rax
  mov rcx, [privWs]
  cmp rcx, [limitBytes]
  jb .next_proc
  invoke GetTickCount64
  mov [nowTick], rax
  mov rbx, [pApp]
  mov rcx, rax
  sub rcx, [rbx + TRACKED_APP.LastTrimTick]
  cmp rcx, 60000
  jb .next_proc
  stdcall TrimWorkingSetPid, [pe.th32ProcessID]
  mov rbx, [pApp]
  mov rax, [nowTick]
  mov [rbx + TRACKED_APP.LastTrimTick], rax

.next_proc:
  invoke Process32NextW, [hSnap], addr pe
  test eax, eax
  jnz .proc_loop

.close_snap:
  invoke CloseHandle, [hSnap]

.post_snap:
  ; Update Keep awake
  mov [wantAwake], 0
  cmp [g_Paused], 0
  jne .apply_awake
  mov [i], 0
.awake_loop:
  mov eax, [i]
  cmp eax, [g_AppCount]
  jae .apply_awake
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  cmp [rbx + TRACKED_APP.IsRunning], 0
  je .awake_next
  cmp [rbx + TRACKED_APP.PreventSleep], 0
  je .awake_next
  mov [wantAwake], 1
  jmp .apply_awake
.awake_next:
  inc [i]
  jmp .awake_loop
.apply_awake:
  stdcall SetKeepAwake, [wantAwake]

  ; Auto-trim check
  cmp [g_Paused], 0
  jne .ui
  cmp [g_AutoTrimEnabled], 0
  je .ui
  mov eax, [g_MemPercent]
  cmp eax, [g_AutoTrimThreshold]
  jl .ui
  invoke GetTickCount64
  mov rcx, rax
  sub rcx, [g_LastAutoTrimTick]
  cmp rcx, AUTO_TRIM_COOLDOWN_MS
  jb .ui
  mov [g_LastAutoTrimTick], rax
  stdcall TrimBackgroundProcesses

.ui:
  stdcall CpuGuardTick
  stdcall UpdateSelectionUI, 0
  ret
endp

; ---------------------------------------------------------------------------
; Add running process modal dialog
; ---------------------------------------------------------------------------
proc ShowListContextMenu uses rbx, hwnd, x, y
  locals
    hMenu dq ?
  endl
  mov [hwnd], rcx
  mov [x], rdx
  mov [y], r8
  invoke SendMessageW, [g_hAppList], LB_GETCURSEL, 0, 0
  cmp eax, -1
  je .done
  invoke CreatePopupMenu
  mov [hMenu], rax
  invoke AppendMenuW, [hMenu], MF_STRING, IDM_LIST_CLEAN, szMenuCleanApp
  invoke AppendMenuW, [hMenu], MF_STRING, IDM_LIST_SUSPEND, szMenuSuspend
  invoke AppendMenuW, [hMenu], MF_STRING, IDM_LIST_RESUME, szMenuResume
  invoke AppendMenuW, [hMenu], MF_SEPARATOR, 0, 0
  invoke AppendMenuW, [hMenu], MF_STRING, IDM_LIST_REMOVE, szBtnRemove
  invoke TrackPopupMenu, [hMenu], TPM_RIGHTBUTTON, [x], [y], 0, [hwnd], 0
  invoke DestroyMenu, [hMenu]
.done:
  ret
endp

proc ApplyCalmPower uses rsi
  locals
    pActive dq ?
  endl
  mov [pActive], 0
  invoke PowerGetActiveScheme, 0, addr pActive
  test eax, eax
  jnz .done
  mov rsi, [pActive]
  test rsi, rsi
  jz .done
  mov rax, [rsi]
  mov qword [g_PrevPowerScheme], rax
  mov rax, [rsi + 8]
  mov qword [g_PrevPowerScheme + 8], rax
  invoke LocalFree, [pActive]

  invoke PowerSetActiveScheme, 0, addr g_PowerSaverGuid
  test eax, eax
  jnz .done
  mov [g_CalmSwitchedPower], 1
  stdcall EnumPowerPlans
  stdcall PopulatePowerCombo
.done:
  ret
endp

proc RestoreCalmPower
  cmp [g_CalmSwitchedPower], 0
  je .done
  invoke PowerSetActiveScheme, 0, addr g_PrevPowerScheme
  mov [g_CalmSwitchedPower], 0
  stdcall EnumPowerPlans
  stdcall PopulatePowerCombo
.done:
  ret
endp

; ---------------------------------------------------------------------------
; Dark combobox subclass (replaces white outer border & arrow button)
; ---------------------------------------------------------------------------
proc DarkComboWndProc uses rbx rsi, hwnd, uMsg, wParam, lParam
  locals
    ps     PAINTSTRUCT
    rc     RECT
    txtBuf rw 128
    oldPen dq ?
    oldFnt dq ?
    hBr    dq ?
    retVal dq ?
    yMid   dd ?
    x0     dd ?
    y0     dd ?
    x1     dd ?
    y1     dd ?
    x2     dd ?
    sel    dd ?
  endl
  mov [hwnd], rcx
  mov [uMsg], rdx
  mov [wParam], r8
  mov [lParam], r9
  mov rcx, [uMsg]
  mov eax, ecx
  cmp eax, WM_ERASEBKGND
  je .erase
  cmp eax, WM_NCPAINT
  je .ncpaint
  cmp eax, WM_PAINT
  je .paint
  cmp eax, CB_SETCURSEL
  je .call_and_redraw
  cmp eax, WM_COMMAND
  je .call_and_redraw
  cmp eax, WM_SETFOCUS
  je .call_and_redraw
  cmp eax, WM_KILLFOCUS
  je .call_and_redraw
  cmp eax, WM_LBUTTONUP
  je .call_and_redraw
  invoke CallWindowProcW, [g_OrigComboProc], [hwnd], [uMsg], [wParam], [lParam]
  ret

.call_and_redraw:
  invoke CallWindowProcW, [g_OrigComboProc], [hwnd], [uMsg], [wParam], [lParam]
  mov [retVal], rax
  invoke InvalidateRect, [hwnd], 0, 0
  mov rax, [retVal]
  ret

.erase:
  mov eax, 1
  ret

.ncpaint:
  invoke GetWindowDC, [hwnd]
  test rax, rax
  jz .ret0
  mov rbx, rax
  invoke GetWindowRect, [hwnd], addr rc
  mov eax, [rc.right]
  sub eax, [rc.left]
  mov [rc.right], eax
  mov eax, [rc.bottom]
  sub eax, [rc.top]
  mov [rc.bottom], eax
  mov [rc.left], 0
  mov [rc.top], 0
  invoke FrameRect, rbx, addr rc, [g_BrBorder]
  invoke ReleaseDC, [hwnd], rbx
.ret0:
  xor eax, eax
  ret

.paint:
  invoke BeginPaint, [hwnd], addr ps
  mov rbx, rax
  invoke GetClientRect, [hwnd], addr rc
  invoke FillRect, rbx, addr rc, [g_BrControl]

  invoke GetFocus
  mov rcx, [g_BrBorder]
  cmp rax, [hwnd]
  jne .frame
  mov rcx, [g_BrBorderFocus]
.frame:
  mov [hBr], rcx
  invoke FrameRect, rbx, addr rc, [hBr]

  invoke SendMessageW, [hwnd], CB_GETCURSEL, 0, 0
  mov [sel], eax
  cmp eax, -1
  je .chevron

  invoke SendMessageW, [hwnd], CB_GETLBTEXT, [sel], addr txtBuf
  invoke SelectObject, rbx, [g_hFont]
  mov [oldFnt], rax
  invoke SetBkMode, rbx, TRANSPARENT
  invoke SetTextColor, rbx, CLR_TEXT_PRIMARY
  mov eax, [rc.left]
  add eax, 8
  mov [rc.left], eax
  mov eax, [rc.right]
  sub eax, 24
  mov [rc.right], eax
  invoke DrawTextW, rbx, addr txtBuf, -1, addr rc, DT_LEFT or DT_VCENTER or DT_SINGLELINE or DT_NOPREFIX or DT_END_ELLIPSIS
  invoke SelectObject, rbx, [oldFnt]
  invoke GetClientRect, [hwnd], addr rc

.chevron:
  invoke SelectObject, rbx, [g_PenChevron]
  mov [oldPen], rax
  mov eax, [rc.bottom]
  shr eax, 1
  mov [yMid], eax
  sub eax, 2
  mov [y0], eax
  mov eax, [yMid]
  add eax, 1
  mov [y1], eax
  mov eax, [rc.right]
  sub eax, 15
  mov [x0], eax
  add eax, 3
  mov [x1], eax
  add eax, 3
  mov [x2], eax
  invoke MoveToEx, rbx, [x0], [y0], 0
  invoke LineTo, rbx, [x1], [y1]
  invoke LineTo, rbx, [x2], [y0]
  invoke SelectObject, rbx, [oldPen]

  invoke EndPaint, [hwnd], addr ps
  xor eax, eax
  ret
endp

; ---------------------------------------------------------------------------
; Owner-draw renderer for dark buttons, checkboxes & comboboxes
; ---------------------------------------------------------------------------
proc DrawOwnerItem uses rbx rsi rdi, pDis
  locals
    txtBuf   rw 128
    rc       RECT
    chkRect  RECT
    isChk    dd ?
    checked  dd ?
    fgColor  dd ?
    oldPen   dq ?
    yMid     dd ?
  endl
  mov [pDis], rcx
  mov rsi, [pDis]
  mov eax, [rsi + DRAWITEMSTRUCT.CtlType]
  cmp eax, ODT_COMBOBOX
  je .draw_combo
  cmp eax, ODT_BUTTON
  je .draw_button
  ret

.draw_combo:
  mov rbx, [rsi + DRAWITEMSTRUCT.hDC]
  invoke SetBkMode, rbx, TRANSPARENT
  mov rax, [g_BrControl]
  mov edx, [rsi + DRAWITEMSTRUCT.itemState]
  test edx, ODS_SELECTED
  jz .cb_bg
  mov rax, [g_BrSelected]
.cb_bg:
  invoke FillRect, rbx, addr rsi + DRAWITEMSTRUCT.rcItem, rax
  mov eax, [rsi + DRAWITEMSTRUCT.itemID]
  cmp eax, -1
  je .done
  invoke SendMessageW, [rsi + DRAWITEMSTRUCT.hwndItem], CB_GETLBTEXT, eax, addr txtBuf
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.left]
  add eax, 8
  mov [rc.left], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.top]
  mov [rc.top], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.right]
  sub eax, 6
  mov [rc.right], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.bottom]
  mov [rc.bottom], eax
  invoke SetTextColor, rbx, CLR_TEXT_PRIMARY
  invoke DrawTextW, rbx, addr txtBuf, -1, addr rc, DT_LEFT or DT_VCENTER or DT_SINGLELINE or DT_NOPREFIX or DT_END_ELLIPSIS
  jmp .done

.draw_button:
  mov rbx, [rsi + DRAWITEMSTRUCT.hDC]
  invoke SetBkMode, rbx, TRANSPARENT
  invoke GetWindowTextW, [rsi + DRAWITEMSTRUCT.hwndItem], addr txtBuf, 128

  mov [isChk], 0
  mov [checked], 0
  mov eax, [rsi + DRAWITEMSTRUCT.CtlID]
  cmp eax, IDC_CHK_ECO
  jne .ck1
  mov [isChk], 1
  mov edx, [g_ChkEcoState]
  mov [checked], edx
  jmp .ck_done
.ck1:
  cmp eax, IDC_CHK_KEEP_AWAKE
  jne .ck2
  mov [isChk], 1
  mov edx, [g_ChkAwakeState]
  mov [checked], edx
  jmp .ck_done
.ck2:
  cmp eax, IDC_CHK_AUTO_TRIM
  jne .ck3
  mov [isChk], 1
  mov edx, [g_AutoTrimEnabled]
  mov [checked], edx
  jmp .ck_done
.ck3:
  cmp eax, IDC_CHK_CPU_GUARD
  jne .ck4
  mov [isChk], 1
  mov edx, [g_CpuGuardEnabled]
  mov [checked], edx
  jmp .ck_done
.ck4:
  cmp eax, IDC_CHK_CALM
  jne .ck5
  mov [isChk], 1
  mov edx, [g_CalmActive]
  mov [checked], edx
  jmp .ck_done
.ck5:
  cmp eax, IDC_CHK_STARTUP
  jne .ck_done
  mov [isChk], 1
  mov edx, [g_StartupEnabled]
  mov [checked], edx
.ck_done:
  cmp [isChk], 0
  jne .render_checkbox

  mov rax, [g_BrControl]
  mov edx, [rsi + DRAWITEMSTRUCT.itemState]
  test edx, ODS_SELECTED
  jz .btn_not_press
  mov rax, [g_BrPress]
  jmp .btn_fill
.btn_not_press:
  test edx, ODS_DISABLED
  jz .btn_fill
  mov rax, [g_BrSurface]
.btn_fill:
  invoke FillRect, rbx, addr rsi + DRAWITEMSTRUCT.rcItem, rax
  mov rax, [g_BrBorder]
  mov edx, [rsi + DRAWITEMSTRUCT.itemState]
  test edx, ODS_FOCUS
  jz .btn_bdr
  mov rax, [g_BrBorderFocus]
.btn_bdr:
  invoke FrameRect, rbx, addr rsi + DRAWITEMSTRUCT.rcItem, rax
  mov [fgColor], CLR_TEXT_PRIMARY
  mov edx, [rsi + DRAWITEMSTRUCT.itemState]
  test edx, ODS_DISABLED
  jz .btn_txt
  mov [fgColor], CLR_TEXT_DISABLED
.btn_txt:
  invoke SetTextColor, rbx, [fgColor]
  invoke DrawTextW, rbx, addr txtBuf, -1, addr rsi + DRAWITEMSTRUCT.rcItem, DT_CENTER or DT_VCENTER or DT_SINGLELINE or DT_NOPREFIX or DT_END_ELLIPSIS
  jmp .done

.render_checkbox:
  invoke FillRect, rbx, addr rsi + DRAWITEMSTRUCT.rcItem, [g_BrSurface]
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.top]
  mov edx, [rsi + DRAWITEMSTRUCT.rcItem.bottom]
  add eax, edx
  shr eax, 1
  sub eax, 7
  mov [yMid], eax
  mov [chkRect.left], 0
  mov [chkRect.top], eax
  mov [chkRect.right], 14
  add eax, 14
  mov [chkRect.bottom], eax
  invoke FillRect, rbx, addr chkRect, [g_BrSurface]
  invoke FrameRect, rbx, addr chkRect, [g_BrBorderFocus]
  cmp [checked], 0
  je .chk_label
  invoke SelectObject, rbx, [g_PenCheck]
  mov [oldPen], rax
  mov eax, [yMid]
  add eax, 7
  invoke MoveToEx, rbx, 3, eax, 0
  mov eax, [yMid]
  add eax, 10
  invoke LineTo, rbx, 6, eax
  mov eax, [yMid]
  add eax, 4
  invoke LineTo, rbx, 11, eax
  invoke SelectObject, rbx, [oldPen]
.chk_label:
  mov [rc.left], 22
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.top]
  mov [rc.top], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.right]
  mov [rc.right], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.bottom]
  mov [rc.bottom], eax
  invoke SetTextColor, rbx, CLR_TEXT_PRIMARY
  invoke DrawTextW, rbx, addr txtBuf, -1, addr rc, DT_LEFT or DT_VCENTER or DT_SINGLELINE or DT_NOPREFIX or DT_END_ELLIPSIS

.done:
  ret
endp

; ---------------------------------------------------------------------------
; Main window procedure
; ---------------------------------------------------------------------------
proc MainWndProc uses rbx rsi rdi, hwnd, uMsg, wParam, lParam
  locals
    ps    PAINTSTRUCT
    rc    RECT
    buf   rw 128
    ctxX   dd ?
    ctxY   dd ?
    dupIdx dd ?
  endl
  mov [hwnd], rcx
  mov [uMsg], rdx
  mov [wParam], r8
  mov [lParam], r9
  mov rax, [hwnd]
  mov rcx, [uMsg]
  mov eax, ecx
  cmp [g_WakeMsg], 0
  je .not_wake
  cmp eax, [g_WakeMsg]
  je .wake
.not_wake:
  cmp eax, WM_CREATE
  je .create
  cmp eax, WM_TIMER
  je .timer
  cmp eax, WM_PAINT
  je .paint
  cmp eax, WM_DRAWITEM
  je .draw_item
  cmp eax, WM_CTLCOLORSTATIC
  je .ctl_static
  cmp eax, WM_CTLCOLORLISTBOX
  je .ctl_list
  cmp eax, WM_CTLCOLORBTN
  je .ctl_static
  cmp eax, WM_TRAYICON
  je .tray
  cmp eax, WM_CONTEXTMENU
  je .ctx_menu
  cmp eax, WM_COMMAND
  je .command
  cmp eax, WM_CLOSE
  je .close
  cmp eax, WM_DESTROY
  je .destroy
  invoke DefWindowProcW, [hwnd], [uMsg], [wParam], [lParam]
  ret

.wake:
  invoke ShowWindow, [hwnd], SW_SHOW
  invoke SetForegroundWindow, [hwnd]
  xor eax, eax
  ret

.create:
  stdcall BuildMainControls, [hwnd]
  xor eax, eax
  ret

.timer:
  stdcall RefreshAllState, 0
  xor eax, eax
  ret

.paint:
  invoke BeginPaint, [hwnd], addr ps
  mov rbx, rax
  ; Left card frame + surface + header
  invoke FillRect, rbx, addr g_CardLeftRect, [g_BrSurface]
  invoke FrameRect, rbx, addr g_CardLeftRect, [g_BrBorder]
  invoke FillRect, rbx, addr g_HdrLeftRect, [g_BrHeader]
  invoke FrameRect, rbx, addr g_HdrLeftRect, [g_BrBorder]
  ; Application card frame + surface + header
  invoke FillRect, rbx, addr g_CardAppRect, [g_BrSurface]
  invoke FrameRect, rbx, addr g_CardAppRect, [g_BrBorder]
  invoke FillRect, rbx, addr g_HdrAppRect, [g_BrHeader]
  invoke FrameRect, rbx, addr g_HdrAppRect, [g_BrBorder]
  ; System card frame + surface + header
  invoke FillRect, rbx, addr g_CardSysRect, [g_BrSurface]
  invoke FrameRect, rbx, addr g_CardSysRect, [g_BrBorder]
  invoke FillRect, rbx, addr g_HdrSysRect, [g_BrHeader]
  invoke FrameRect, rbx, addr g_HdrSysRect, [g_BrBorder]
  ; Bottom status bar
  invoke FillRect, rbx, addr g_StatusBarRect, [g_BrSurface]
  invoke FillRect, rbx, addr g_StatusTopLine, [g_BrBorder]
  ; Horizontal dividers inside cards
  invoke FillRect, rbx, addr g_DivAppRect, [g_BrBorder]
  invoke FillRect, rbx, addr g_DivSysRect, [g_BrBorder]
  ; Custom MemoryBar (x=306..758, y=340..348)
  invoke FillRect, rbx, addr g_MemBarBorderRect, [g_BrBorder]
  mov [rc.left], 307
  mov [rc.top], 341
  mov [rc.right], 757
  mov [rc.bottom], 347
  invoke FillRect, rbx, addr rc, [g_BrWindow]
  mov eax, [g_MemPercent]
  imul eax, 450
  xor edx, edx
  mov ecx, 100
  div ecx
  test eax, eax
  jz .end_paint
  add eax, 307
  mov [rc.right], eax
  invoke FillRect, rbx, addr rc, [g_BrBarFill]
.end_paint:
  invoke EndPaint, [hwnd], addr ps
  xor eax, eax
  ret

.draw_item:
  stdcall DrawOwnerItem, [lParam]
  mov eax, 1
  ret

.ctl_static:
  invoke GetDlgCtrlID, [lParam]
  cmp eax, IDC_LBL_HDR_APPS
  je .ctl_hdr
  cmp eax, IDC_LBL_DETAIL_HDR
  je .ctl_hdr
  cmp eax, IDC_LBL_HDR_SYS
  je .ctl_hdr
  cmp eax, IDC_LBL_KEY_1
  jb .ctl_surface_chk
  cmp eax, IDC_LBL_KEY_9
  jbe .ctl_muted
.ctl_surface_chk:
  cmp eax, IDC_LBL_HINT_1
  je .ctl_muted
  cmp eax, IDC_LBL_HINT_2
  je .ctl_muted
  cmp eax, IDC_LBL_MODE_HINT
  je .ctl_muted
  cmp eax, IDC_LBL_STATUSBAR
  je .ctl_muted
  cmp eax, IDC_LBL_SUMMARY
  je .ctl_muted
  invoke SetTextColor, [wParam], CLR_TEXT_PRIMARY
  invoke SetBkColor, [wParam], CLR_SURFACE_BG
  mov rax, [g_BrSurface]
  ret
.ctl_muted:
  invoke SetTextColor, [wParam], CLR_TEXT_MUTED
  invoke SetBkColor, [wParam], CLR_SURFACE_BG
  mov rax, [g_BrSurface]
  ret
.ctl_hdr:
  invoke SetTextColor, [wParam], CLR_TEXT_PRIMARY
  invoke SetBkColor, [wParam], CLR_HEADER_BG
  mov rax, [g_BrHeader]
  ret

.ctl_list:
  invoke SetTextColor, [wParam], CLR_TEXT_PRIMARY
  invoke SetBkColor, [wParam], CLR_SURFACE_BG
  mov rax, [g_BrSurface]
  ret

.tray:
  mov rax, [lParam]
  cmp eax, WM_RBUTTONUP
  je .tray_menu
  cmp eax, WM_LBUTTONDBLCLK
  je .wake
  xor eax, eax
  ret
.tray_menu:
  stdcall ShowTrayMenu, [hwnd]
  xor eax, eax
  ret

.ctx_menu:
  mov rax, [wParam]
  cmp rax, [g_hAppList]
  jne .ret0
  movsx eax, word [lParam]
  mov [ctxX], eax
  mov rax, [lParam]
  shr rax, 16
  movsx eax, ax
  mov [ctxY], eax
  stdcall ShowListContextMenu, [hwnd], [ctxX], [ctxY]
  xor eax, eax
  ret

.command:
  movzx eax, word [wParam]
  cmp eax, IDC_APP_LIST
  je .list_evt
  cmp eax, IDC_BTN_ADD_PROC
  je .cmd_add_proc
  cmp eax, IDC_BTN_ADD_FILE
  je .cmd_add_file
  cmp eax, IDC_BTN_AFFINITY
  je .cmd_affinity
  cmp eax, IDC_BTN_REMOVE
  je .cmd_remove
  cmp eax, IDC_BTN_APPLY
  je .cmd_apply
  cmp eax, IDC_BTN_CLEAN_APP
  je .cmd_clean_app
  cmp eax, IDC_BTN_CLEAN_ALL
  je .cmd_clean_all
  cmp eax, IDC_CMB_PRIORITY
  je .cmd_combo_redraw
  cmp eax, IDC_CMB_IO
  je .cmd_combo_redraw
  cmp eax, IDC_CMB_MAX_RAM
  je .cmd_combo_redraw
  cmp eax, IDC_CHK_ECO
  je .cmd_chk_eco
  cmp eax, IDC_CHK_KEEP_AWAKE
  je .cmd_chk_awake
  cmp eax, IDC_CHK_AUTO_TRIM
  je .cmd_auto_trim
  cmp eax, IDC_CMB_THRESHOLD
  je .cmd_threshold
  cmp eax, IDC_CMB_POWER
  je .cmd_power
  cmp eax, IDC_CHK_CPU_GUARD
  je .cmd_cpu_guard
  cmp eax, IDC_CHK_CALM
  je .cmd_calm
  cmp eax, IDC_CHK_STARTUP
  je .cmd_startup
  cmp eax, IDC_BTN_ADMIN
  je .cmd_admin
  cmp eax, IDM_LIST_CLEAN
  je .cmd_clean_app
  cmp eax, IDM_LIST_SUSPEND
  je .cmd_suspend
  cmp eax, IDM_LIST_RESUME
  je .cmd_resume
  cmp eax, IDM_LIST_REMOVE
  je .cmd_remove
  cmp eax, IDM_TRAY_OPEN
  je .wake
  cmp eax, IDM_TRAY_CLEAN_ALL
  je .cmd_clean_all
  cmp eax, IDM_TRAY_CALM
  je .cmd_calm_toggle
  cmp eax, IDM_TRAY_PAUSE
  je .cmd_pause_toggle
  cmp eax, IDM_TRAY_EXIT
  je .cmd_exit
  xor eax, eax
  ret

.list_evt:
  mov rax, [wParam]
  shr rax, 16
  cmp ax, LBN_SELCHANGE
  jne .ret0
  stdcall UpdateSelectionUI, 1
  xor eax, eax
  ret

.cmd_add_proc:
  stdcall ShowProcessPicker
  xor eax, eax
  ret

.cmd_add_file:
  cmp [g_AppCount], MAX_APPS
  jae .ret0
  mov word [g_FilePathBuf], 0
  mov [g_ofn.lStructSize], sizeof.OPENFILENAME
  mov rax, [hwnd]
  mov [g_ofn.hwndOwner], rax
  lea rax, [szExeFilter]
  mov [g_ofn.lpstrFilter], rax
  lea rax, [g_FilePathBuf]
  mov [g_ofn.lpstrFile], rax
  mov [g_ofn.nMaxFile], 260
  mov [g_ofn.Flags], OFN_FILEMUSTEXIST or OFN_PATHMUSTEXIST or OFN_HIDEREADONLY
  invoke GetOpenFileNameW, addr g_ofn
  test eax, eax
  jz .ret0
  lea rsi, [g_FilePathBuf]
  mov rdi, rsi
.find_slash:
  mov ax, [rsi]
  test ax, ax
  jz .got_name
  cmp ax, '\'
  jne .next_ch
  lea rdi, [rsi + 2]
.next_ch:
  add rsi, 2
  jmp .find_slash
.got_name:
  mov [dupIdx], 0
.add_file_dup:
  mov eax, [dupIdx]
  cmp eax, [g_AppCount]
  jae .add_file_new
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx + TRACKED_APP.Name]
  invoke lstrcmpiW, rbx, rdi
  test eax, eax
  jz .add_file_existing
  inc [dupIdx]
  jmp .add_file_dup
.add_file_existing:
  invoke SendMessageW, [g_hAppList], LB_SETCURSEL, [dupIdx], 0
  stdcall UpdateSelectionUI, 1
  xor eax, eax
  ret
.add_file_new:
  mov eax, [g_AppCount]
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  invoke lstrcpynW, addr rbx + TRACKED_APP.Name, rdi, 64
  invoke lstrcpyW, addr rbx + TRACKED_APP.Path, addr g_FilePathBuf
  mov [rbx + TRACKED_APP.Priority], 2
  mov [rbx + TRACKED_APP.IoPriority], 2
  mov [rbx + TRACKED_APP.EfficiencyMode], 0
  mov [rbx + TRACKED_APP.PreventSleep], 0
  mov [rbx + TRACKED_APP.AutoTrimMb], 0
  mov [rbx + TRACKED_APP.AffinityMask], 0
  mov [rbx + TRACKED_APP.LastTrimTick], 0
  inc [g_AppCount]
  stdcall SaveSettings
  stdcall RebuildAppList
  stdcall RefreshAllState, 0
  xor eax, eax
  ret

.cmd_affinity:
  stdcall ShowAffinityDialog
  xor eax, eax
  ret

.cmd_suspend:
  invoke SendMessageW, [g_hAppList], LB_GETCURSEL, 0, 0
  cmp eax, -1
  je .ret0
  cmp eax, [g_AppCount]
  jae .ret0
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  stdcall ForEachAppPidAction, rbx, 1
  test eax, eax
  jz .suspend_none
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgSuspended
  xor eax, eax
  ret
.suspend_none:
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgNotRunning
  xor eax, eax
  ret

.cmd_resume:
  invoke SendMessageW, [g_hAppList], LB_GETCURSEL, 0, 0
  cmp eax, -1
  je .ret0
  cmp eax, [g_AppCount]
  jae .ret0
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  stdcall ForEachAppPidAction, rbx, 2
  test eax, eax
  jz .resume_none
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgResumed
  xor eax, eax
  ret
.resume_none:
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgNotRunning
  xor eax, eax
  ret

.cmd_remove:
  invoke SendMessageW, [g_hAppList], LB_GETCURSEL, 0, 0
  cmp eax, -1
  je .ret0
  cmp eax, [g_AppCount]
  jae .ret0
  mov ecx, eax
  inc ecx
.shift:
  cmp ecx, [g_AppCount]
  jae .shift_done
  mov eax, ecx
  dec eax
  imul rdi, rax, sizeof.TRACKED_APP
  lea rdi, [g_Apps + rdi]
  imul rsi, rcx, sizeof.TRACKED_APP
  lea rsi, [g_Apps + rsi]
  push rcx
  mov rcx, sizeof.TRACKED_APP
  rep movsb
  pop rcx
  inc ecx
  jmp .shift
.shift_done:
  dec [g_AppCount]
  stdcall SaveSettings
  stdcall RebuildAppList
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgRemoved
  xor eax, eax
  ret

.cmd_chk_eco:
  xor [g_ChkEcoState], 1
  invoke InvalidateRect, [g_hChkEco], 0, 0
  xor eax, eax
  ret

.cmd_chk_awake:
  xor [g_ChkAwakeState], 1
  invoke InvalidateRect, [g_hChkAwake], 0, 0
  xor eax, eax
  ret

.cmd_apply:
  invoke SendMessageW, [g_hAppList], LB_GETCURSEL, 0, 0
  cmp eax, -1
  je .ret0
  cmp eax, [g_AppCount]
  jae .ret0
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  invoke SendMessageW, [g_hCmbPrio], CB_GETCURSEL, 0, 0
  mov [rbx + TRACKED_APP.Priority], eax
  invoke SendMessageW, [g_hCmbIo], CB_GETCURSEL, 0, 0
  mov [rbx + TRACKED_APP.IoPriority], eax
  mov eax, [g_ChkEcoState]
  mov [rbx + TRACKED_APP.EfficiencyMode], eax
  mov eax, [g_ChkAwakeState]
  mov [rbx + TRACKED_APP.PreventSleep], eax
  invoke SendMessageW, [g_hCmbMaxRam], CB_GETCURSEL, 0, 0
  stdcall MaxRamIndexToMb, eax
  mov [rbx + TRACKED_APP.AutoTrimMb], eax
  stdcall SaveSettings
  stdcall RefreshAllState, 1
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgApplied
  xor eax, eax
  ret

.cmd_clean_app:
  invoke SendMessageW, [g_hAppList], LB_GETCURSEL, 0, 0
  cmp eax, -1
  je .ret0
  cmp eax, [g_AppCount]
  jae .ret0
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  stdcall ForEachAppPidAction, rbx, 0
  test eax, eax
  jz .clean_app_none
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgCleanedApp
  xor eax, eax
  ret
.clean_app_none:
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgNotRunning
  xor eax, eax
  ret

.cmd_clean_all:
  stdcall TrimBackgroundProcesses
  test edx, edx
  jz .clean_no_sb
  invoke wsprintfW, addr buf, szMsgCleanAllSb, eax
  jmp .clean_show
.clean_no_sb:
  invoke wsprintfW, addr buf, szMsgCleanAll, eax
.clean_show:
  invoke SetWindowTextW, [g_hLblStatusBar], addr buf
  stdcall RefreshAllState, 0
  xor eax, eax
  ret

.cmd_auto_trim:
  xor [g_AutoTrimEnabled], 1
  invoke InvalidateRect, [g_hChkAutoTrim], 0, 0
  stdcall SaveSettings
  xor eax, eax
  ret

.cmd_combo_redraw:
  mov rax, [wParam]
  shr rax, 16
  cmp ax, CBN_SELCHANGE
  je .do_combo_redraw
  cmp ax, 8 ; CBN_CLOSEUP
  jne .ret0
.do_combo_redraw:
  invoke InvalidateRect, [lParam], 0, 0
  xor eax, eax
  ret

.cmd_threshold:
  mov rax, [wParam]
  shr rax, 16
  cmp ax, CBN_SELCHANGE
  jne .ret0
  invoke InvalidateRect, [lParam], 0, 0
  invoke SendMessageW, [g_hCmbThreshold], CB_GETCURSEL, 0, 0
  cmp eax, 0
  je .set_thr_70
  cmp eax, 1
  je .set_thr_80
  cmp eax, 3
  je .set_thr_90
  mov [g_AutoTrimThreshold], 85
  jmp .save_thr
.set_thr_70:
  mov [g_AutoTrimThreshold], 70
  jmp .save_thr
.set_thr_80:
  mov [g_AutoTrimThreshold], 80
  jmp .save_thr
.set_thr_90:
  mov [g_AutoTrimThreshold], 90
.save_thr:
  stdcall SaveSettings
  xor eax, eax
  ret

.cmd_power:
  mov rax, [wParam]
  shr rax, 16
  cmp ax, CBN_SELCHANGE
  jne .ret0
  invoke InvalidateRect, [lParam], 0, 0
  invoke SendMessageW, [g_hCmbPower], CB_GETCURSEL, 0, 0
  cmp eax, 0
  jl .ret0
  cmp eax, [g_PowerPlanCount]
  jae .ret0
  imul rbx, rax, sizeof.POWER_PLAN_ITEM
  lea rdx, [g_PowerPlans + rbx + POWER_PLAN_ITEM.Id]
  invoke PowerSetActiveScheme, 0, rdx
  test eax, eax
  jnz .power_fail
  mov [g_CalmSwitchedPower], 0
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgPowerSwitched
  xor eax, eax
  ret
.power_fail:
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgPowerFailed
  xor eax, eax
  ret

.cmd_cpu_guard:
  xor [g_CpuGuardEnabled], 1
  invoke InvalidateRect, [g_hChkGuard], 0, 0
  stdcall SaveSettings
  stdcall CpuGuardTick
  xor eax, eax
  ret

.cmd_calm_toggle:
.cmd_calm:
  xor [g_CalmActive], 1
  invoke InvalidateRect, [g_hChkCalm], 0, 0
.apply_calm_hint:
  cmp [g_CalmActive], 0
  je .calm_off
  stdcall ApplyCalmPower
  stdcall CpuGuardTick
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgCalmOn
  xor eax, eax
  ret
.calm_off:
  stdcall RestoreCalmPower
  stdcall CpuGuardTick
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgCalmOff
  xor eax, eax
  ret

.cmd_pause_toggle:
  xor [g_Paused], 1
  cmp [g_Paused], 0
  je .pause_off
  stdcall CpuGuardReleaseAll
  invoke SetWindowTextW, [g_hLblModeHint], szEmpty
.pause_off:
  stdcall UpdateSummaryLabel
  invoke SetWindowTextW, [g_hLblStatusBar], szMsgPausedToggled
  xor eax, eax
  ret

.cmd_startup:
  xor [g_StartupEnabled], 1
  invoke InvalidateRect, [g_hChkStartup], 0, 0
  stdcall SetStartupEnabled, [g_StartupEnabled]
  xor eax, eax
  ret

.cmd_admin:
  cmp [g_hMutex], 0
  je .admin_exec
  invoke CloseHandle, [g_hMutex]
  mov [g_hMutex], 0
.admin_exec:
  invoke GetModuleFileNameW, 0, addr g_FilePathBuf, 260
  invoke ShellExecuteW, 0, szVerbRunAs, addr g_FilePathBuf, 0, 0, SW_SHOW
  cmp rax, 32
  jg .cmd_exit
  invoke CreateMutexW, 0, 0, szMutexName
  mov [g_hMutex], rax
  xor eax, eax
  ret

.close:
  cmp [g_ExitRequested], 0
  jne .do_destroy
  invoke ShowWindow, [hwnd], SW_HIDE
  xor eax, eax
  ret

.cmd_exit:
  mov [g_ExitRequested], 1
.do_destroy:
  invoke KillTimer, [hwnd], ID_TIMER_REFRESH
  invoke DestroyWindow, [hwnd]
  xor eax, eax
  ret

.destroy:
  invoke PostQuitMessage, 0
.ret0:
  xor eax, eax
  ret
endp

include 'interop.inc'
include 'config.inc'
include 'guard.inc'
include 'dialogs.inc'

; ---------------------------------------------------------------------------
; Read-only data
; ---------------------------------------------------------------------------
section '.rdata' data readable

szAppName          du 'Praxelyr', 0
szMainClass        du 'Praxelyr.FASM.Main', 0
szPickClass        du 'Praxelyr.FASM.Picker', 0
szAffClass         du 'Praxelyr.FASM.Affinity', 0
szBtnPhys          du 'Physical', 0
szBtnP             du 'P-cores', 0
szBtnE             du 'E-cores', 0
szBtnOk            du 'OK', 0
szCpuFmt           du 'CPU %u', 0
szExeFilter        du 'Programs (*.exe)', 0, '*.exe', 0, 'All files (*.*)', 0, '*.*', 0, 0
szMenuCleanApp     du 'Clean RAM', 0
szMenuSuspend      du 'Suspend', 0
szMenuResume       du 'Resume', 0
szMsgSuspended     du 'Suspended process', 0
szMsgResumed       du 'Resumed process', 0
szKeyAff           du 'Affinity', 0
szMutexName        du 'Local\Praxelyr.FASM.SingleInstance', 0
szWakeMsgName      du 'Praxelyr.WakeWindow', 0
szFontName         du 'Segoe UI', 0
szDarkTheme        du 'DarkMode_Explorer', 0
szDarkCombo        du 'DarkMode_CFD', 0
szVerbRunAs        du 'runas', 0
szRunKey           du 'SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 0
szStartupFmt       du '"%s" --minimized', 0
szEnvAppData       du 'APPDATA', 0
szDirFmt           du '%s\Praxelyr', 0
szIniFmt           du '%s\praxelyr-asm.ini', 0
szIniFallback      du 'praxelyr-asm.ini', 0
szPrivProfile      du 'SeProfileSingleProcessPrivilege', 0
szPrivBasePrio     du 'SeIncreaseBasePriorityPrivilege', 0
szPrivDebug        du 'SeDebugPrivilege', 0

szClsStatic        du 'STATIC', 0
szClsButton        du 'BUTTON', 0
szClsListBox       du 'LISTBOX', 0
szClsCombo         du 'COMBOBOX', 0
szClsEdit          du 'EDIT', 0
szSearchPlaceholder du 'Search process...', 0
szPickCountFmt     du '%s (%u)', 0
szAffTitleFmt      du 'CPU affinity ', 2014h, ' %s', 0
szPickCoresFmt     du 'Pick CPU cores (%u total)', 0
szCpuPFmt          du 'CPU %u (P)', 0
szCpuEFmt          du 'CPU %u (E)', 0
szBtnHalf1         du '1st half', 0
szBtnHalf2         du '2nd half', 0

szHdrApps          du 'Applications', 0
szHdrApp           du 'Application', 0
szHdrSys           du 'System', 0
szAppHdrFmt        du 'Application ', 2014h, ' %s', 0
szBtnAddProc       du 'Add process', 0
szBtnAddFile       du 'Add file', 0
szBtnRemove        du 'Remove', 0
szBtnApply         du 'Apply', 0
szBtnClean         du 'Clean', 0
szBtnSet           du 'Set...', 0
szBtnCleanAll      du 'Clean all RAM', 0
szBtnAdmin         du 'Run as admin', 0
szBtnAdd           du 'Add', 0
szBtnCancel        du 'Cancel', 0

szLblStatus        du 'Status', 0
szLblPid           du 'PID', 0
szLblMem           du 'Memory', 0
szLblPath          du 'Path', 0
szLblPrio          du 'Priority', 0
szLblIo            du 'I/O', 0
szLblAff           du 'Affinity', 0
szLblMaxRam        du 'Max RAM', 0
szChkEco           du 'Efficiency mode', 0
szChkAwake         du 'Keep awake', 0
szChkAutoTrim      du 'Auto-clean if RAM >=', 0
szChkGuard         du 'CPU guard', 0
szChkCalm          du 'Calm mode', 0
szChkStartup       du 'Start with Windows', 0

szHintTrim         du 'Frees unused RAM', 0
szHintPower        du 'Power plan', 0
szHintCalmOn       du 'Calm active', 0
szHintGuardingFmt  du 'Guarding (%u)', 0
szRate2s           du '2s', 0
szRatePaused       du 'Paused', 0
szAll              du 'All', 0
szDash             du 2014h, 0
szEmpty            du 0
szReady            du 'Ready', 0
szPickTitle        du 'Add running process', 0
szByName           du 'No path access (by name)', 0
szStRunning        du 'Running', 0
szStNotRunning     du 'Not running', 0
szStDenied         du 'Running (access denied)', 0

szPrioIdle         du 'Idle', 0
szPrioBelow        du 'Below normal', 0
szPrioNormal       du 'Normal', 0
szPrioAbove        du 'Above normal', 0
szPrioHigh         du 'High', 0
szIoVeryLow        du 'Very low', 0
szIoLow            du 'Low', 0
szIoNormal         du 'Normal', 0
szIoHigh           du 'High', 0
szRamOff           du 'Off', 0
szRam256           du '256 MB', 0
szRam512           du '512 MB', 0
szRam1G            du '1 GB', 0
szRam2G            du '2 GB', 0
szRam4G            du '4 GB', 0
szPct70            du '70%', 0
szPct80            du '80%', 0
szPct85            du '85%', 0
szPct90            du '90%', 0

szMenuOpen         du 'Open Praxelyr', 0
szMenuCleanAll     du 'Clean all RAM', 0
szMenuCalm         du 'Calm mode', 0
szMenuPause        du 'Pause tuning', 0
szMenuExit         du 'Exit', 0

szMsgRemoved       du 'Removed', 0
szMsgApplied       du 'Applied', 0
szMsgCleanedApp    du 'Cleaned RAM for process', 0
szMsgCleanAll      du 'Cleaned RAM (%u apps)', 0
szMsgCleanAllSb    du 'Cleaned RAM (%u apps + standby)', 0
szMsgPowerSwitched du 'Power plan updated', 0
szMsgPowerFailed   du 'Can', 27h, 't change power plan', 0
szMsgNotRunning    du 'Process not running', 0
szMsgCalmOn        du 'Calm mode on', 0
szMsgCalmOff       du 'Calm mode off', 0
szMsgPausedToggled du 'Pause toggled', 0

szRoleAdm          du 'Admin', 0
szRoleStd          du 'Standard', 0
szSummaryFmt       du '%s ', 00B7h, ' %u tracked ', 00B7h, ' %s ', 00B7h, ' FASM', 0
szSysMemFmt        du '%I64u MB free / %I64u MB total (%u%% used)', 0
szFmtU             du '%u', 0
szFmtMb            du '%I64u MB', 0
szFmtHex           du '0x%I64X', 0
szFmtHexRaw        du '%I64X', 0
szArgMinimized     du '--minimized', 0

szSecGeneral       du 'General', 0
szAppSecFmt        du 'App%u', 0
szKeyAutoTrim      du 'AutoTrim', 0
szKeyThreshold     du 'Threshold', 0
szKeyCpuGuard      du 'CpuGuard', 0
szKeyCount         du 'Count', 0
szKeyName          du 'Name', 0
szKeyPath          du 'Path', 0
szKeyPrio          du 'Priority', 0
szKeyIo            du 'IoPriority', 0
szKeyEco           du 'Efficiency', 0
szKeyAwake         du 'KeepAwake', 0
szKeyMaxRam        du 'MaxRamMb', 0

szProtDwm          du 'dwm.exe', 0
szProtCsrss        du 'csrss.exe', 0
szProtExplorer     du 'explorer.exe', 0
szProtAudio        du 'audiodg.exe', 0
szProtSvchost      du 'svchost.exe', 0
szProtWinlogon     du 'winlogon.exe', 0
szProtLsass        du 'lsass.exe', 0
szProtServices     du 'services.exe', 0

g_CardLeftRect     RECT 12, 12, 282, 533
g_HdrLeftRect      RECT 12, 12, 282, 38
g_CardAppRect      RECT 294, 12, 768, 272
g_HdrAppRect       RECT 294, 12, 768, 38
g_DivAppRect       RECT 306, 134, 756, 135
g_CardSysRect      RECT 294, 284, 768, 533
g_HdrSysRect       RECT 294, 284, 768, 310
g_DivSysRect       RECT 306, 353, 756, 354
g_StatusBarRect    RECT 0, 536, 800, 565
g_StatusTopLine    RECT 0, 536, 800, 537
g_MemBarRect       RECT 306, 340, 758, 348
g_MemBarBorderRect RECT 306, 340, 758, 348
; Power Saver GUID: a1841308-3541-4fab-bc81-f71556f20b4a
g_PowerSaverGuid   dd 0A1841308h
                   dw 03541h, 04FABh
                   db 0BCh, 081h, 0F7h, 015h, 056h, 0F2h, 00Bh, 04Ah

; ---------------------------------------------------------------------------
; Writable data (.bss / globals)
; ---------------------------------------------------------------------------
section '.data' data readable writeable

g_hInstance         dq ?
g_hMutex            dq ?
g_hMain             dq ?
g_hWinEvent         dq ?
g_hIconLarge        dq ?
g_hIconSmall        dq ?
g_hFont             dq ?
g_hFontBold         dq ?
g_BrWindow          dq ?
g_BrSurface         dq ?
g_BrHeader          dq ?
g_BrControl         dq ?
g_BrPress           dq ?
g_BrSelected        dq ?
g_BrBorder          dq ?
g_BrBorderFocus     dq ?
g_BrBarFill         dq ?
g_BrAccent          dq ?
g_hFontSmall        dq ?
g_hPickFilter       dq ?
g_hPickAdd          dq ?
g_hAffList          dq ?
g_hAffOk            dq ?
g_AffMask           dq ?
g_AffAllMask        dq ?
g_PickFilterRect    RECT
g_PickListRect      RECT
g_AffListRect       RECT
g_PenCheck          dq ?
g_PenChevron        dq ?
g_OrigComboProc     dq ?
g_ChkEcoState       dd ?
g_ChkAwakeState     dd ?
g_StartupEnabled    dd ?

g_hAppList          dq ?
g_hLblDetailHdr     dq ?
g_hLblStatus        dq ?
g_hLblPid           dq ?
g_hLblMem           dq ?
g_hLblPath          dq ?
g_hCmbPrio          dq ?
g_hCmbIo            dq ?
g_hChkEco           dq ?
g_hLblAff           dq ?
g_hCmbMaxRam        dq ?
g_hChkAwake         dq ?
g_hLblSysMem        dq ?
g_hChkAutoTrim      dq ?
g_hCmbThreshold     dq ?
g_hCmbPower         dq ?
g_hChkGuard         dq ?
g_hChkCalm          dq ?
g_hLblModeHint      dq ?
g_hChkStartup       dq ?
g_hLblStatusBar     dq ?
g_hLblSummary       dq ?
g_hPickList         dq ?

g_WakeMsg           dd ?
g_IsAdmin           dd ?
g_MemPercent        dd ?
g_AutoTrimEnabled   dd ?
g_AutoTrimThreshold dd 85
g_CpuGuardEnabled   dd ?
g_CalmActive        dd ?
g_Paused            dd ?
g_ExitRequested     dd ?
g_AppCount          dd ?
g_PowerPlanCount    dd ?
g_ActivePlanIdx     dd -1
g_PickCount         dd ?
g_LastAutoTrimTick  dq ?

g_PhysMask          dq ?
g_PCoreMask         dq ?
g_ECoreMask         dq ?

g_wc                WNDCLASSEX
g_wcPick            WNDCLASSEX
g_wcAff             WNDCLASSEX
g_msg               MSG
g_nid               NOTIFYICONDATAW_MIN
g_ofn               OPENFILENAME
g_FilePathBuf       rw 260
g_SysInfo           rb 64
g_PrevPowerScheme   rb 16
g_CalmSwitchedPower dd ?
g_AffAppIdx            dd ?
g_AffCpuCount          dd ?
g_CpuCount             dd 1
g_PrevSavedCount       dd 0
g_LastHintCode         dd -1
g_GuardGen             dd 0
g_GuardRestrainedCount dd 0
g_GuardLastTick        dq 0
g_GuardEntries         rb (MAX_GUARD_PROCS * sizeof.GUARD_ENTRY)

g_AppDir            rw 260
g_IniPath           rw 280
g_Apps              rb (MAX_APPS * sizeof.TRACKED_APP)
g_PowerPlans        rb (MAX_POWER_PLANS * sizeof.POWER_PLAN_ITEM)
g_PickItems         rb (MAX_PICK_PROCS * sizeof.PICK_ITEM)

; ---------------------------------------------------------------------------
; Imports
; ---------------------------------------------------------------------------
section '.idata' import data readable writeable

library \
  kernel32,  'KERNEL32.DLL', \
  kernel32x, 'KERNEL32.DLL', \
  user32,    'USER32.DLL', \
  user32x,   'USER32.DLL', \
  gdi32,     'GDI32.DLL', \
  advapi32,  'ADVAPI32.DLL', \
  shell32,   'SHELL32.DLL', \
  comctl32,  'COMCTL32.DLL', \
  comdlg32,  'COMDLG32.DLL', \
  dwmapi,    'DWMAPI.DLL', \
  uxtheme,   'UXTHEME.DLL', \
  ntdll,     'NTDLL.DLL', \
  powrprof,  'POWRPROF.DLL'

include 'api/kernel32.inc'
include 'api/user32.inc'
include 'api/gdi32.inc'
include 'api/advapi32.inc'
include 'api/shell32.inc'
include 'api/comctl32.inc'
include 'api/comdlg32.inc'

import kernel32x, \
  QueryFullProcessImageNameW,       'QueryFullProcessImageNameW', \
  K32GetProcessMemoryInfo,          'K32GetProcessMemoryInfo', \
  K32EmptyWorkingSet,               'K32EmptyWorkingSet', \
  SetProcessInformation,            'SetProcessInformation', \
  GetLogicalProcessorInformationEx, 'GetLogicalProcessorInformationEx', \
  ProcessIdToSessionId,             'ProcessIdToSessionId', \
  GetTickCount64,                   'GetTickCount64', \
  GlobalMemoryStatusEx,             'GlobalMemoryStatusEx', \
  Process32FirstW,                  'Process32FirstW', \
  Process32NextW,                   'Process32NextW'

import user32x, \
  ChangeWindowMessageFilterEx, 'ChangeWindowMessageFilterEx', \
  AllowSetForegroundWindow,    'AllowSetForegroundWindow', \
  SetWindowLongPtrW,           'SetWindowLongPtrW'

import dwmapi, \
  DwmSetWindowAttribute, 'DwmSetWindowAttribute'

import uxtheme, \
  SetWindowTheme, 'SetWindowTheme'

import ntdll, \
  NtQueryInformationProcess, 'NtQueryInformationProcess', \
  NtSetInformationProcess,   'NtSetInformationProcess', \
  NtSetSystemInformation,    'NtSetSystemInformation', \
  NtSuspendProcess,          'NtSuspendProcess', \
  NtResumeProcess,           'NtResumeProcess'

import powrprof, \
  PowerGetActiveScheme,   'PowerGetActiveScheme', \
  PowerSetActiveScheme,   'PowerSetActiveScheme', \
  PowerEnumerate,         'PowerEnumerate', \
  PowerReadFriendlyName,  'PowerReadFriendlyName'

; ---------------------------------------------------------------------------
; Resources (embedded Praxelyr.ico)
; ---------------------------------------------------------------------------
section '.rsrc' resource data readable

directory RT_ICON, icons, \
          RT_GROUP_ICON, group_icons, \
          RT_VERSION, versions, \
          RT_MANIFEST, manifests

resource icons, \
         1, LANG_NEUTRAL, icon_data

resource group_icons, \
         IDI_APP_ICON, LANG_NEUTRAL, main_icon

resource versions, \
         1, LANG_NEUTRAL, version_data

resource manifests, \
         1, LANG_NEUTRAL, manifest_data

icon main_icon, icon_data, 'Assets\Praxelyr.ico'

versioninfo version_data, VOS__WINDOWS32, VFT_APP, VFT2_UNKNOWN, LANG_ENGLISH + SUBLANG_DEFAULT, 0, \
  'FileDescription',  'Praxelyr', \
  'LegalCopyright',   'Copyright (c) 2026 echotry (echonyte)', \
  'FileVersion',      '1.0.0.0', \
  'ProductVersion',   '1.0.0.0', \
  'ProductName',      'Praxelyr', \
  'OriginalFilename', 'praxelyr.exe'

resdata manifest_data
  file 'Assets\praxelyr.manifest'
endres
