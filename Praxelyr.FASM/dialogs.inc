; Process picker and CPU affinity dialogs

EN_SETFOCUS = 0x0100
EN_KILLFOCUS = 0x0200

proc ContainsInsensitiveW uses rsi rdi, lpHaystack, lpNeedle
  mov [lpHaystack], rcx
  mov [lpNeedle], rdx
  mov rsi, [lpHaystack]
  mov rdi, [lpNeedle]
  test rdi, rdi
  jz .yes
  cmp word [rdi], 0
  je .yes
  test rsi, rsi
  jz .no

.outer:
  mov ax, [rsi]
  test ax, ax
  jz .no
  push rsi
  push rdi
.inner:
  mov cx, [rdi]
  test cx, cx
  jz .match
  mov ax, [rsi]
  test ax, ax
  jz .no_match
  cmp ax, 'A'
  jb .a_ok
  cmp ax, 'Z'
  ja .a_ok
  add ax, 32
.a_ok:
  cmp cx, 'A'
  jb .c_ok
  cmp cx, 'Z'
  ja .c_ok
  add cx, 32
.c_ok:
  cmp ax, cx
  jne .no_match
  add rsi, 2
  add rdi, 2
  jmp .inner
.match:
  pop rdi
  pop rsi
.yes:
  mov eax, 1
  ret
.no_match:
  pop rdi
  pop rsi
  add rsi, 2
  jmp .outer
.no:
  xor eax, eax
  ret
endp

proc CenterRectOverMain, w, h, pX, pY
  locals
    rc RECT
  endl
  mov [w], rcx
  mov [h], rdx
  mov [pX], r8
  mov [pY], r9
  invoke GetWindowRect, [g_hMain], addr rc
  mov eax, [rc.left]
  add eax, [rc.right]
  sub eax, dword [w]
  sar eax, 1
  cmp eax, 20
  jge .x_ok
  mov eax, 20
.x_ok:
  mov rcx, [pX]
  mov [rcx], eax

  mov eax, [rc.top]
  add eax, [rc.bottom]
  sub eax, dword [h]
  sar eax, 1
  cmp eax, 20
  jge .y_ok
  mov eax, 20
.y_ok:
  mov rcx, [pY]
  mov [rcx], eax
  ret
endp

; ---------------------------------------------------------------------------
; Process picker dialog
; ---------------------------------------------------------------------------
proc PopulatePickerList uses rbx rsi
  locals
    query  rw 128
    idx    dd ?
    rowIdx dd ?
  endl
  mov word [query], 0
  invoke GetWindowTextW, [g_hPickFilter], addr query, 128
  invoke SendMessageW, [g_hPickList], LB_RESETCONTENT, 0, 0

  mov [idx], 0
  mov [rowIdx], 0
.loop:
  mov eax, [idx]
  cmp eax, [g_PickCount]
  jae .finish
  imul rbx, rax, sizeof.PICK_ITEM
  lea rbx, [g_PickItems + rbx]

  cmp word [query], 0
  je .add_row
  lea rcx, [rbx + PICK_ITEM.Name]
  stdcall ContainsInsensitiveW, rcx, addr query
  test eax, eax
  jnz .add_row
  lea rcx, [rbx + PICK_ITEM.Path]
  stdcall ContainsInsensitiveW, rcx, addr query
  test eax, eax
  jz .next

.add_row:
  invoke SendMessageW, [g_hPickList], LB_ADDSTRING, 0, szEmpty
  mov [rowIdx], eax
  cmp eax, -1
  je .next
  invoke SendMessageW, [g_hPickList], LB_SETITEMDATA, [rowIdx], [idx]

.next:
  inc [idx]
  jmp .loop

.finish:
  invoke SendMessageW, [g_hPickList], LB_GETCOUNT, 0, 0
  test eax, eax
  jz .none
  invoke SendMessageW, [g_hPickList], LB_SETCURSEL, 0, 0
  invoke EnableWindow, [g_hPickAdd], 1
  ret
.none:
  invoke EnableWindow, [g_hPickAdd], 0
  ret
endp

proc PickSelectedProcess uses rbx rsi, hwnd
  locals
    rowIdx  dd ?
    itemIdx dd ?
    dupIdx  dd ?
  endl
  mov [hwnd], rcx
  invoke SendMessageW, [g_hPickList], LB_GETCURSEL, 0, 0
  cmp eax, -1
  je .done
  mov [rowIdx], eax
  invoke SendMessageW, [g_hPickList], LB_GETITEMDATA, [rowIdx], 0
  mov [itemIdx], eax
  cmp eax, 0
  jl .done
  cmp eax, [g_PickCount]
  jae .done

  imul rsi, rax, sizeof.PICK_ITEM
  lea rsi, [g_PickItems + rsi]

  ; Check for duplicate by executable name
  mov [dupIdx], 0
.dup_loop:
  mov eax, [dupIdx]
  cmp eax, [g_AppCount]
  jae .add_new
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx + TRACKED_APP.Name]
  invoke lstrcmpiW, rbx, addr rsi + PICK_ITEM.Name
  test eax, eax
  jz .select_existing
  inc [dupIdx]
  jmp .dup_loop

.select_existing:
  invoke SendMessageW, [g_hAppList], LB_SETCURSEL, [dupIdx], 0
  stdcall UpdateSelectionUI, 1
  invoke DestroyWindow, [hwnd]
  ret

.add_new:
  cmp [g_AppCount], MAX_APPS
  jae .done
  mov eax, [g_AppCount]
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  invoke lstrcpynW, addr rbx + TRACKED_APP.Name, addr rsi + PICK_ITEM.Name, 64
  invoke lstrcpynW, addr rbx + TRACKED_APP.Path, addr rsi + PICK_ITEM.Path, 260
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
  invoke DestroyWindow, [hwnd]
.done:
  ret
endp

proc ShowProcessPicker uses rbx rsi
  locals
    hDlg    dq ?
    msg     MSG
    hSnap   dq ?
    pe      PROCESSENTRY32W
    pathBuf rw 260
    privWs  dq ?
    cnt     dd ?
    dupIdx  dd ?
    posX    dd ?
    posY    dd ?
    pItem   dq ?
  endl
  mov [g_PickCount], 0
  stdcall CenterRectOverMain, 560, 440, addr posX, addr posY
  invoke CreateWindowExW, WS_EX_DLGMODALFRAME, szPickClass, szPickTitle, \
    WS_OVERLAPPED or WS_CAPTION or WS_SYSMENU, \
    [posX], [posY], 560, 440, [g_hMain], 0, [g_hInstance], 0
  mov [hDlg], rax
  stdcall ApplyDarkChrome, [hDlg]

  ; Frame rects (client is ~544 x 401)
  mov [g_PickFilterRect.left], 12
  mov [g_PickFilterRect.top], 12
  mov [g_PickFilterRect.right], 532
  mov [g_PickFilterRect.bottom], 40
  mov [g_PickListRect.left], 12
  mov [g_PickListRect.top], 48
  mov [g_PickListRect.right], 532
  mov [g_PickListRect.bottom], 353

  stdcall MakeCtrl, szClsEdit, szEmpty, WS_CHILD or WS_VISIBLE or ES_AUTOHSCROLL, 20, 17, 504, 18, IDC_PICK_FILTER, [hDlg], [g_hFont]
  mov [g_hPickFilter], rax
  invoke SendMessageW, [g_hPickFilter], EM_SETCUEBANNER, 0, szSearchPlaceholder

  stdcall MakeCtrl, szClsListBox, szEmpty, WS_CHILD or WS_VISIBLE or WS_VSCROLL or LBS_NOTIFY or LBS_OWNERDRAWFIXED or LBS_NOINTEGRALHEIGHT, 13, 49, 518, 303, IDC_PICK_LIST, [hDlg], [g_hFont]
  mov [g_hPickList], rax
  invoke SendMessageW, [g_hPickList], LB_SETITEMHEIGHT, 0, 38

  stdcall MakeCtrl, szClsButton, szBtnAdd, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 364, 363, 80, 28, IDC_PICK_ADD, [hDlg], [g_hFont]
  mov [g_hPickAdd], rax
  stdcall MakeCtrl, szClsButton, szBtnCancel, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 452, 363, 80, 28, IDC_PICK_CANCEL, [hDlg], [g_hFont]

  ; Enumerate and deduplicate processes by executable name
  mov [cnt], 0
  invoke CreateToolhelp32Snapshot, TH32CS_SNAPPROCESS, 0
  cmp rax, -1
  je .show
  mov [hSnap], rax
  mov [pe.dwSize], sizeof.PROCESSENTRY32W
  invoke Process32FirstW, [hSnap], addr pe
  test eax, eax
  jz .close_snap

.ploop:
  mov eax, [pe.th32ProcessID]
  cmp eax, 0
  je .pnext
  cmp eax, 4
  je .pnext

  ; Query path (best-effort)
  stdcall TryQueryProcessBasics, eax, addr pathBuf, 260, addr privWs

  ; Check duplicate by Name
  mov [dupIdx], 0
.dup_loop:
  mov eax, [dupIdx]
  cmp eax, [cnt]
  jae .add_new
  imul rbx, rax, sizeof.PICK_ITEM
  lea rbx, [g_PickItems + rbx]
  lea rdx, [rbx + PICK_ITEM.Name]
  invoke lstrcmpiW, addr pe.szExeFile, rdx
  test eax, eax
  jz .found_dup
  inc [dupIdx]
  jmp .dup_loop

.found_dup:
  inc [rbx + PICK_ITEM.Count]
  cmp word [rbx + PICK_ITEM.Path], 0
  jne .pnext
  cmp word [pathBuf], 0
  je .pnext
  invoke lstrcpynW, addr rbx + PICK_ITEM.Path, addr pathBuf, 260
  jmp .pnext

.add_new:
  cmp [cnt], MAX_PICK_PROCS
  jae .close_snap
  mov eax, [cnt]
  imul rbx, rax, sizeof.PICK_ITEM
  lea rbx, [g_PickItems + rbx]
  mov [pItem], rbx
  mov eax, [pe.th32ProcessID]
  mov [rbx + PICK_ITEM.Pid], eax
  mov [rbx + PICK_ITEM.Count], 1
  invoke lstrcpynW, addr rbx + PICK_ITEM.Name, addr pe.szExeFile, 64
  mov rbx, [pItem]
  invoke lstrcpynW, addr rbx + PICK_ITEM.Path, addr pathBuf, 260
  inc [cnt]

.pnext:
  invoke Process32NextW, [hSnap], addr pe
  test eax, eax
  jnz .ploop

.close_snap:
  invoke CloseHandle, [hSnap]
  mov eax, [cnt]
  mov [g_PickCount], eax

.show:
  stdcall PopulatePickerList
  invoke EnableWindow, [g_hMain], 0
  invoke ShowWindow, [hDlg], SW_SHOW
  invoke SetFocus, [g_hPickFilter]
.mloop:
  invoke IsWindow, [hDlg]
  test eax, eax
  jz .done
  invoke GetMessageW, addr msg, 0, 0, 0
  test eax, eax
  jg .dispatch_pick
  mov rbx, rax
  invoke IsWindow, [hDlg]
  test eax, eax
  jz .no_destroy_pick
  invoke DestroyWindow, [hDlg]
.no_destroy_pick:
  test ebx, ebx
  jnz .done
  invoke PostQuitMessage, dword [msg.wParam]
  jmp .done
.dispatch_pick:
  cmp [msg.message], WM_KEYDOWN
  jne .def_pick
  cmp [msg.wParam], VK_ESCAPE
  je .esc_pick
  cmp [msg.wParam], VK_RETURN
  je .ent_pick
  jmp .def_pick
.esc_pick:
  invoke DestroyWindow, [hDlg]
  jmp .mloop
.ent_pick:
  invoke PostMessageW, [hDlg], WM_COMMAND, IDC_PICK_ADD, 0
  jmp .mloop
.def_pick:
  invoke TranslateMessage, addr msg
  invoke DispatchMessageW, addr msg
  jmp .mloop
.done:
  invoke EnableWindow, [g_hMain], 1
  invoke SetForegroundWindow, [g_hMain]
  ret
endp

proc PickerWndProc uses rbx rsi rdi, hwnd, uMsg, wParam, lParam
  locals
    ps      PAINTSTRUCT
    rc      RECT
    barRc   RECT
    divRc   RECT
    txtBuf  rw 128
    oldFnt  dq ?
    hBr     dq ?
    itemIdx dd ?
    fgClr   dd ?
    pItem   dq ?
    isSel   dd ?
  endl
  mov [hwnd], rcx
  mov [uMsg], rdx
  mov [wParam], r8
  mov [lParam], r9
  mov rcx, [uMsg]
  mov eax, ecx
  cmp eax, WM_PAINT
  je .paint
  cmp eax, WM_DRAWITEM
  je .draw_item
  cmp eax, WM_CTLCOLOREDIT
  je .ctl_edit
  cmp eax, WM_CTLCOLORSTATIC
  je .ctl_color
  cmp eax, WM_CTLCOLORLISTBOX
  je .ctl_list
  cmp eax, WM_CTLCOLORBTN
  je .ctl_color
  cmp eax, WM_COMMAND
  je .cmd
  cmp eax, WM_CLOSE
  je .close
  invoke DefWindowProcW, [hwnd], [uMsg], [wParam], [lParam]
  ret

.paint:
  invoke BeginPaint, [hwnd], addr ps
  mov rbx, rax
  ; Search box frame
  invoke FillRect, rbx, addr g_PickFilterRect, [g_BrSurface]
  invoke GetFocus
  mov rcx, [g_BrBorder]
  cmp rax, [g_hPickFilter]
  jne .pf_bdr
  mov rcx, [g_BrBorderFocus]
.pf_bdr:
  mov [hBr], rcx
  invoke FrameRect, rbx, addr g_PickFilterRect, [hBr]
  ; List frame
  invoke FillRect, rbx, addr g_PickListRect, [g_BrSurface]
  invoke FrameRect, rbx, addr g_PickListRect, [g_BrBorder]
  invoke EndPaint, [hwnd], addr ps
  xor eax, eax
  ret

.draw_item:
  mov rsi, [lParam]
  mov eax, [rsi + DRAWITEMSTRUCT.CtlType]
  cmp eax, ODT_LISTBOX
  je .draw_row
  stdcall DrawOwnerItem, rsi
  mov eax, 1
  ret

.draw_row:
  mov eax, [rsi + DRAWITEMSTRUCT.itemID]
  cmp eax, -1
  je .draw_done
  invoke SendMessageW, [rsi + DRAWITEMSTRUCT.hwndItem], LB_GETITEMDATA, eax, 0
  mov [itemIdx], eax
  cmp eax, 0
  jl .draw_done
  cmp eax, [g_PickCount]
  jae .draw_done

  imul rdi, rax, sizeof.PICK_ITEM
  lea rdi, [g_PickItems + rdi]
  mov [pItem], rdi

  mov rbx, [rsi + DRAWITEMSTRUCT.hDC]
  mov [isSel], 0
  mov rcx, [g_BrSurface]
  mov edx, [rsi + DRAWITEMSTRUCT.itemState]
  test edx, ODS_SELECTED
  jz .row_bg
  mov [isSel], 1
  mov rcx, [g_BrSelected]
.row_bg:
  mov [hBr], rcx
  invoke FillRect, rbx, addr rsi + DRAWITEMSTRUCT.rcItem, [hBr]

  ; Left 2px accent bar when selected
  cmp [isSel], 0
  je .row_div
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.left]
  mov [barRc.left], eax
  add eax, 2
  mov [barRc.right], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.top]
  mov [barRc.top], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.bottom]
  mov [barRc.bottom], eax
  invoke FillRect, rbx, addr barRc, [g_BrAccent]

.row_div:
  ; Bottom 1px divider
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.left]
  mov [divRc.left], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.right]
  mov [divRc.right], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.bottom]
  mov [divRc.bottom], eax
  dec eax
  mov [divRc.top], eax
  invoke FillRect, rbx, addr divRc, [g_BrBorder]

  invoke SetBkMode, rbx, TRANSPARENT

  ; Title line (Name or Name (N))
  mov rdi, [pItem]
  cmp [rdi + PICK_ITEM.Count], 1
  jbe .plain_name
  lea rcx, [txtBuf]
  lea rdx, [szPickCountFmt]
  lea r8, [rdi + PICK_ITEM.Name]
  mov r9d, [rdi + PICK_ITEM.Count]
  invoke wsprintfW, rcx, rdx, r8, r9d
  jmp .draw_title
.plain_name:
  invoke lstrcpynW, addr txtBuf, addr rdi + PICK_ITEM.Name, 128

.draw_title:
  invoke SelectObject, rbx, [g_hFont]
  mov [oldFnt], rax
  mov eax, CLR_TEXT_PRIMARY
  cmp [isSel], 0
  je .title_clr
  mov eax, CLR_TEXT_BRIGHT
.title_clr:
  mov [fgClr], eax
  invoke SetTextColor, rbx, [fgClr]

  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.left]
  add eax, 10
  mov [rc.left], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.right]
  sub eax, 10
  mov [rc.right], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.top]
  add eax, 4
  mov [rc.top], eax
  add eax, 16
  mov [rc.bottom], eax
  invoke DrawTextW, rbx, addr txtBuf, -1, addr rc, DT_LEFT or DT_VCENTER or DT_SINGLELINE or DT_NOPREFIX or DT_END_ELLIPSIS

  ; Subtext line (Path or No path access)
  invoke SelectObject, rbx, [g_hFontSmall]
  invoke SetTextColor, rbx, CLR_TEXT_MUTED
  mov eax, [rc.bottom]
  mov [rc.top], eax
  add eax, 15
  mov [rc.bottom], eax
  mov rdi, [pItem]
  lea rdx, [rdi + PICK_ITEM.Path]
  cmp word [rdi + PICK_ITEM.Path], 0
  jne .draw_sub
  lea rdx, [szByName]
.draw_sub:
  invoke DrawTextW, rbx, rdx, -1, addr rc, DT_LEFT or DT_VCENTER or DT_SINGLELINE or DT_NOPREFIX or DT_END_ELLIPSIS
  invoke SelectObject, rbx, [oldFnt]

.draw_done:
  mov eax, 1
  ret

.ctl_edit:
  invoke SetTextColor, [wParam], CLR_TEXT_PRIMARY
  invoke SetBkColor, [wParam], CLR_SURFACE_BG
  mov rax, [g_BrSurface]
  ret

.ctl_color:
  invoke SetTextColor, [wParam], CLR_TEXT_PRIMARY
  invoke SetBkColor, [wParam], CLR_WINDOW_BG
  mov rax, [g_BrWindow]
  ret

.ctl_list:
  invoke SetTextColor, [wParam], CLR_TEXT_PRIMARY
  invoke SetBkColor, [wParam], CLR_SURFACE_BG
  mov rax, [g_BrSurface]
  ret

.cmd:
  movzx eax, word [wParam]
  cmp eax, IDC_PICK_FILTER
  je .cmd_filter
  cmp eax, IDC_PICK_LIST
  je .cmd_list
  cmp eax, IDC_PICK_ADD
  je .cmd_add
  cmp eax, IDC_PICK_CANCEL
  je .close
  xor eax, eax
  ret

.cmd_filter:
  mov rax, [wParam]
  shr rax, 16
  cmp ax, EN_CHANGE
  je .filter_change
  cmp ax, EN_SETFOCUS
  je .filter_focus
  cmp ax, EN_KILLFOCUS
  je .filter_focus
  xor eax, eax
  ret
.filter_change:
  stdcall PopulatePickerList
  xor eax, eax
  ret
.filter_focus:
  invoke InvalidateRect, [hwnd], addr g_PickFilterRect, 0
  xor eax, eax
  ret

.cmd_list:
  mov rax, [wParam]
  shr rax, 16
  cmp ax, LBN_DBLCLK
  je .cmd_add
  cmp ax, LBN_SELCHANGE
  jne .ret0
  invoke SendMessageW, [g_hPickList], LB_GETCURSEL, 0, 0
  xor edx, edx
  cmp eax, -1
  setne dl
  invoke EnableWindow, [g_hPickAdd], edx
  xor eax, eax
  ret

.cmd_add:
  stdcall PickSelectedProcess, [hwnd]
  xor eax, eax
  ret

.close:
  invoke DestroyWindow, [hwnd]
.ret0:
  xor eax, eax
  ret
endp

; ---------------------------------------------------------------------------
; CPU affinity dialog
; ---------------------------------------------------------------------------
proc ShowAffinityDialog uses rbx
  locals
    hDlg       dq ?
    msg        MSG
    titleBuf   rw 96
    hdrBuf     rw 64
    cpuCnt     dd ?
    visRows    dd ?
    listHeight dd ?
    dlgH       dd ?
    yBtn       dd ?
    idx        dd ?
    posX       dd ?
    posY       dd ?
    pBtn3      dq ?
    pBtn4      dq ?
  endl
  invoke SendMessageW, [g_hAppList], LB_GETCURSEL, 0, 0
  cmp eax, -1
  je .ret
  cmp eax, [g_AppCount]
  jae .ret
  mov [g_AffAppIdx], eax
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]

  mov eax, [g_CpuCount]
  cmp eax, 1
  jge .cmin
  mov eax, 1
.cmin:
  cmp eax, 64
  jle .cmax
  mov eax, 64
.cmax:
  mov [cpuCnt], eax
  mov [g_AffCpuCount], eax

  ; allMask = (cpuCnt == 64) ? -1 : ((1 << cpuCnt) - 1)
  cmp eax, 64
  je .all_64
  mov rcx, 1
  push rax
  mov eax, [cpuCnt]
  mov ecx, eax
  mov rax, 1
  shl rax, cl
  dec rax
  mov [g_AffAllMask], rax
  pop rax
  jmp .init_mask
.all_64:
  mov rax, -1
  mov [g_AffAllMask], rax

.init_mask:
  mov rax, [rbx + TRACKED_APP.AffinityMask]
  test rax, rax
  jnz .mask_custom
  mov rax, [g_AffAllMask]
.mask_custom:
  and rax, [g_AffAllMask]
  mov [g_AffMask], rax

  ; Dialog title: CPU affinity — <name>
  lea rcx, [titleBuf]
  lea rdx, [szAffTitleFmt]
  lea r8, [rbx + TRACKED_APP.Name]
  invoke wsprintfW, rcx, rdx, r8

  ; visibleRows = min(cpuCnt, 10)
  mov eax, [cpuCnt]
  cmp eax, 10
  jle .vr_ok
  mov eax, 10
.vr_ok:
  mov [visRows], eax
  imul eax, 24
  add eax, 8
  mov [listHeight], eax
  add eax, 167
  mov [dlgH], eax

  stdcall CenterRectOverMain, 356, [dlgH], addr posX, addr posY
  invoke CreateWindowExW, WS_EX_DLGMODALFRAME, szAffClass, addr titleBuf, \
    WS_OVERLAPPED or WS_CAPTION or WS_SYSMENU, \
    [posX], [posY], 356, [dlgH], [g_hMain], 0, [g_hInstance], 0
  mov [hDlg], rax
  stdcall ApplyDarkChrome, [hDlg]

  invoke wsprintfW, addr hdrBuf, szPickCoresFmt, [cpuCnt]
  stdcall MakeCtrl, szClsStatic, addr hdrBuf, WS_CHILD or WS_VISIBLE, 12, 12, 316, 20, IDC_LBL_KEY_1, [hDlg], [g_hFont]

  ; List frame rect
  mov [g_AffListRect.left], 12
  mov [g_AffListRect.top], 40
  mov [g_AffListRect.right], 328
  mov eax, 40
  add eax, [listHeight]
  mov [g_AffListRect.bottom], eax

  mov eax, [listHeight]
  sub eax, 2
  stdcall MakeCtrl, szClsListBox, szEmpty, WS_CHILD or WS_VISIBLE or WS_VSCROLL or LBS_NOTIFY or LBS_OWNERDRAWFIXED or LBS_NOINTEGRALHEIGHT, 13, 41, 314, eax, IDC_AFF_LIST, [hDlg], [g_hFont]
  mov [g_hAffList], rax
  invoke SendMessageW, [g_hAffList], LB_SETITEMHEIGHT, 0, 24

  mov [idx], 0
.add_cpus:
  mov eax, [idx]
  cmp eax, [cpuCnt]
  jae .presets
  invoke SendMessageW, [g_hAffList], LB_ADDSTRING, 0, szEmpty
  inc [idx]
  jmp .add_cpus

.presets:
  mov eax, 48
  add eax, [listHeight]
  mov [yBtn], eax

  cmp [g_PCoreMask], 0
  je .half_labels
  cmp [g_ECoreMask], 0
  je .half_labels
  mov rax, szBtnP
  mov [pBtn3], rax
  mov rax, szBtnE
  mov [pBtn4], rax
  jmp .make_presets
.half_labels:
  mov rax, szBtnHalf1
  mov [pBtn3], rax
  mov rax, szBtnHalf2
  mov [pBtn4], rax

.make_presets:
  stdcall MakeCtrl, szClsButton, szAll, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 12, [yBtn], 76, 26, IDC_AFF_ALL, [hDlg], [g_hFont]
  stdcall MakeCtrl, szClsButton, szBtnPhys, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 92, [yBtn], 76, 26, IDC_AFF_PHYS, [hDlg], [g_hFont]
  stdcall MakeCtrl, szClsButton, [pBtn3], WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 172, [yBtn], 76, 26, IDC_AFF_P, [hDlg], [g_hFont]
  stdcall MakeCtrl, szClsButton, [pBtn4], WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 252, [yBtn], 76, 26, IDC_AFF_E, [hDlg], [g_hFont]

  add [yBtn], 36
  stdcall MakeCtrl, szClsButton, szBtnOk, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 160, [yBtn], 80, 28, IDC_AFF_OK, [hDlg], [g_hFont]
  mov [g_hAffOk], rax
  stdcall MakeCtrl, szClsButton, szBtnCancel, WS_CHILD or WS_VISIBLE or BS_OWNERDRAW, 248, [yBtn], 80, 28, IDC_AFF_CANCEL, [hDlg], [g_hFont]

  xor edx, edx
  cmp [g_AffMask], 0
  setne dl
  invoke EnableWindow, [g_hAffOk], edx

  invoke EnableWindow, [g_hMain], 0
  invoke ShowWindow, [hDlg], SW_SHOW
.mloop:
  invoke IsWindow, [hDlg]
  test eax, eax
  jz .done
  invoke GetMessageW, addr msg, 0, 0, 0
  test eax, eax
  jg .dispatch_aff
  mov rbx, rax
  invoke IsWindow, [hDlg]
  test eax, eax
  jz .no_destroy_aff
  invoke DestroyWindow, [hDlg]
.no_destroy_aff:
  test ebx, ebx
  jnz .done
  invoke PostQuitMessage, dword [msg.wParam]
  jmp .done
.dispatch_aff:
  cmp [msg.message], WM_KEYDOWN
  jne .def_aff
  cmp [msg.wParam], VK_ESCAPE
  je .esc_aff
  cmp [msg.wParam], VK_RETURN
  je .ent_aff
  jmp .def_aff
.esc_aff:
  invoke DestroyWindow, [hDlg]
  jmp .mloop
.ent_aff:
  invoke PostMessageW, [hDlg], WM_COMMAND, IDC_AFF_OK, 0
  jmp .mloop
.def_aff:
  invoke TranslateMessage, addr msg
  invoke DispatchMessageW, addr msg
  jmp .mloop
.done:
  invoke EnableWindow, [g_hMain], 1
  invoke SetForegroundWindow, [g_hMain]
.ret:
  ret
endp

proc AffinityWndProc uses rbx rsi, hwnd, uMsg, wParam, lParam
  locals
    ps      PAINTSTRUCT
    chkRc   RECT
    txtRc   RECT
    lblBuf  rw 32
    oldPen  dq ?
    oldFnt  dq ?
    cpuIdx  dd ?
    bitMask dq ?
    yMid    dd ?
    halfCnt dd ?
    x1      dd ?
    y1      dd ?
    x2      dd ?
    y2      dd ?
    x3      dd ?
    y3      dd ?
  endl
  mov [hwnd], rcx
  mov [uMsg], rdx
  mov [wParam], r8
  mov [lParam], r9
  mov rcx, [uMsg]
  mov eax, ecx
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
  cmp eax, WM_COMMAND
  je .cmd
  cmp eax, WM_CLOSE
  je .close
  invoke DefWindowProcW, [hwnd], [uMsg], [wParam], [lParam]
  ret

.paint:
  invoke BeginPaint, [hwnd], addr ps
  mov rbx, rax
  invoke FillRect, rbx, addr g_AffListRect, [g_BrSurface]
  invoke FrameRect, rbx, addr g_AffListRect, [g_BrBorder]
  invoke EndPaint, [hwnd], addr ps
  xor eax, eax
  ret

.draw_item:
  mov rsi, [lParam]
  mov eax, [rsi + DRAWITEMSTRUCT.CtlType]
  cmp eax, ODT_LISTBOX
  je .draw_cpu_row
  stdcall DrawOwnerItem, rsi
  mov eax, 1
  ret

.draw_cpu_row:
  mov eax, [rsi + DRAWITEMSTRUCT.itemID]
  cmp eax, -1
  je .draw_done
  cmp eax, [g_AffCpuCount]
  jae .draw_done
  mov [cpuIdx], eax

  mov rbx, [rsi + DRAWITEMSTRUCT.hDC]
  invoke FillRect, rbx, addr rsi + DRAWITEMSTRUCT.rcItem, [g_BrSurface]

  ; Checkbox box at (left+10, mid-7, 14x14)
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.top]
  add eax, [rsi + DRAWITEMSTRUCT.rcItem.bottom]
  shr eax, 1
  sub eax, 7
  mov [yMid], eax
  mov [chkRc.top], eax
  add eax, 14
  mov [chkRc.bottom], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.left]
  add eax, 10
  mov [chkRc.left], eax
  add eax, 14
  mov [chkRc.right], eax
  invoke FillRect, rbx, addr chkRc, [g_BrSurface]
  invoke FrameRect, rbx, addr chkRc, [g_BrBorderFocus]

  mov ecx, [cpuIdx]
  mov rax, 1
  shl rax, cl
  mov [bitMask], rax
  test [g_AffMask], rax
  jz .cpu_label

  invoke SelectObject, rbx, [g_PenCheck]
  mov [oldPen], rax
  mov eax, [chkRc.left]
  add eax, 3
  mov [x1], eax
  add eax, 3
  mov [x2], eax
  add eax, 5
  mov [x3], eax
  mov eax, [yMid]
  add eax, 7
  mov [y1], eax
  add eax, 3
  mov [y2], eax
  sub eax, 6
  mov [y3], eax
  invoke MoveToEx, rbx, [x1], [y1], 0
  invoke LineTo, rbx, [x2], [y2]
  invoke LineTo, rbx, [x3], [y3]
  invoke SelectObject, rbx, [oldPen]

.cpu_label:
  cmp [g_PCoreMask], 0
  je .lbl_plain
  cmp [g_ECoreMask], 0
  je .lbl_plain
  mov rax, [bitMask]
  test [g_PCoreMask], rax
  jz .lbl_e
  invoke wsprintfW, addr lblBuf, szCpuPFmt, [cpuIdx]
  jmp .lbl_draw
.lbl_e:
  invoke wsprintfW, addr lblBuf, szCpuEFmt, [cpuIdx]
  jmp .lbl_draw
.lbl_plain:
  invoke wsprintfW, addr lblBuf, szCpuFmt, [cpuIdx]

.lbl_draw:
  invoke SelectObject, rbx, [g_hFont]
  mov [oldFnt], rax
  invoke SetBkMode, rbx, TRANSPARENT
  invoke SetTextColor, rbx, CLR_TEXT_PRIMARY
  mov eax, [chkRc.right]
  add eax, 8
  mov [txtRc.left], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.right]
  sub eax, 8
  mov [txtRc.right], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.top]
  mov [txtRc.top], eax
  mov eax, [rsi + DRAWITEMSTRUCT.rcItem.bottom]
  mov [txtRc.bottom], eax
  invoke DrawTextW, rbx, addr lblBuf, -1, addr txtRc, DT_LEFT or DT_VCENTER or DT_SINGLELINE or DT_NOPREFIX or DT_END_ELLIPSIS
  invoke SelectObject, rbx, [oldFnt]

.draw_done:
  mov eax, 1
  ret

.ctl_static:
  invoke SetTextColor, [wParam], CLR_TEXT_MUTED
  invoke SetBkColor, [wParam], CLR_WINDOW_BG
  mov rax, [g_BrWindow]
  ret

.ctl_list:
  invoke SetTextColor, [wParam], CLR_TEXT_PRIMARY
  invoke SetBkColor, [wParam], CLR_SURFACE_BG
  mov rax, [g_BrSurface]
  ret

.cmd:
  movzx eax, word [wParam]
  cmp eax, IDC_AFF_LIST
  je .cmd_list
  cmp eax, IDC_AFF_ALL
  je .preset_all
  cmp eax, IDC_AFF_PHYS
  je .preset_phys
  cmp eax, IDC_AFF_P
  je .preset_p
  cmp eax, IDC_AFF_E
  je .preset_e
  cmp eax, IDC_AFF_OK
  je .ok
  cmp eax, IDC_AFF_CANCEL
  je .close
  xor eax, eax
  ret

.cmd_list:
  mov rax, [wParam]
  shr rax, 16
  cmp ax, LBN_SELCHANGE
  je .toggle_cpu
  cmp ax, LBN_DBLCLK
  je .toggle_cpu
  xor eax, eax
  ret
.toggle_cpu:
  invoke SendMessageW, [g_hAffList], LB_GETCURSEL, 0, 0
  cmp eax, 0
  jl .ret0
  cmp eax, [g_AffCpuCount]
  jae .ret0
  mov ecx, eax
  mov rax, 1
  shl rax, cl
  xor [g_AffMask], rax
  invoke SendMessageW, [g_hAffList], LB_SETCURSEL, -1, 0
  jmp .refresh_list

.preset_all:
  mov rax, [g_AffAllMask]
  mov [g_AffMask], rax
  jmp .refresh_list

.preset_phys:
  mov rax, [g_PhysMask]
  and rax, [g_AffAllMask]
  test rax, rax
  jnz .set_mask
  mov rax, [g_AffAllMask]
.set_mask:
  mov [g_AffMask], rax
  jmp .refresh_list

.preset_p:
  cmp [g_PCoreMask], 0
  je .half1
  cmp [g_ECoreMask], 0
  je .half1
  mov rax, [g_PCoreMask]
  and rax, [g_AffAllMask]
  jmp .set_mask
.half1:
  mov eax, [g_AffCpuCount]
  shr eax, 1
  mov [halfCnt], eax
  test eax, eax
  jz .preset_all
  mov ecx, eax
  mov rax, 1
  shl rax, cl
  dec rax
  and rax, [g_AffAllMask]
  jmp .set_mask

.preset_e:
  cmp [g_PCoreMask], 0
  je .half2
  cmp [g_ECoreMask], 0
  je .half2
  mov rax, [g_ECoreMask]
  and rax, [g_AffAllMask]
  jmp .set_mask
.half2:
  mov eax, [g_AffCpuCount]
  shr eax, 1
  mov ecx, eax
  mov rax, 1
  shl rax, cl
  dec rax
  not rax
  and rax, [g_AffAllMask]
  jmp .set_mask

.refresh_list:
  invoke InvalidateRect, [g_hAffList], 0, 0
  xor edx, edx
  cmp [g_AffMask], 0
  setne dl
  invoke EnableWindow, [g_hAffOk], edx
  xor eax, eax
  ret

.ok:
  mov rax, [g_AffMask]
  test rax, rax
  jz .ret0
  cmp rax, [g_AffAllMask]
  jne .save_mask
  xor eax, eax
.save_mask:
  mov rcx, rax
  mov eax, [g_AffAppIdx]
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  mov [rbx + TRACKED_APP.AffinityMask], rcx
  stdcall SaveSettings
  stdcall UpdateSelectionUI, 1
  stdcall RefreshAllState, 1
.close:
  invoke DestroyWindow, [hwnd]
.ret0:
  xor eax, eax
  ret
endp
