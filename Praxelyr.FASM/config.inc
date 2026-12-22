; INI config (%APPDATA%\Praxelyr\praxelyr-asm.ini)

proc InitConfigPath
  locals
    envBuf rw 260
  endl
  invoke GetEnvironmentVariableW, szEnvAppData, addr envBuf, 260
  test eax, eax
  jz .fallback
  cmp eax, 240            ; truncated or too long for g_AppDir/g_IniPath
  jae .fallback
  lea rcx, [g_AppDir]
  lea rdx, [szDirFmt]
  lea r8, [envBuf]
  invoke wsprintfW, rcx, rdx, r8
  invoke CreateDirectoryW, addr g_AppDir, 0
  lea rcx, [g_IniPath]
  lea rdx, [szIniFmt]
  lea r8, [g_AppDir]
  invoke wsprintfW, rcx, rdx, r8
  ret
.fallback:
  invoke lstrcpyW, addr g_IniPath, szIniFallback
  ret
endp

proc LoadSettings uses rbx
  locals
    secBuf rw 16
    hexBuf rw 32
    cnt    dd ?
    idx    dd ?
    pApp   dq ?
    pDest  dq ?
  endl
  invoke GetPrivateProfileIntW, szSecGeneral, szKeyAutoTrim, 0, addr g_IniPath
  mov [g_AutoTrimEnabled], eax
  invoke GetPrivateProfileIntW, szSecGeneral, szKeyThreshold, 85, addr g_IniPath
  mov [g_AutoTrimThreshold], eax
  invoke GetPrivateProfileIntW, szSecGeneral, szKeyCpuGuard, 0, addr g_IniPath
  mov [g_CpuGuardEnabled], eax

  invoke GetPrivateProfileIntW, szSecGeneral, szKeyCount, 0, addr g_IniPath
  cmp eax, MAX_APPS
  jbe .cnt_ok
  mov eax, MAX_APPS
.cnt_ok:
  mov [g_AppCount], eax
  mov [g_PrevSavedCount], eax
  mov [cnt], eax
  mov [idx], 0

.loop:
  mov eax, [idx]
  cmp eax, [cnt]
  jae .done

  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  mov [pApp], rbx

  lea rcx, [secBuf]
  lea rdx, [szAppSecFmt]
  mov r8d, [idx]
  invoke wsprintfW, rcx, rdx, r8d

  mov rbx, [pApp]
  lea rax, [rbx + TRACKED_APP.Name]
  mov [pDest], rax
  invoke GetPrivateProfileStringW, addr secBuf, szKeyName, szEmpty, [pDest], 64, addr g_IniPath
  mov rbx, [pApp]
  lea rax, [rbx + TRACKED_APP.Path]
  mov [pDest], rax
  invoke GetPrivateProfileStringW, addr secBuf, szKeyPath, szEmpty, [pDest], 260, addr g_IniPath
  invoke GetPrivateProfileIntW, addr secBuf, szKeyPrio, 2, addr g_IniPath
  mov rbx, [pApp]
  mov [rbx + TRACKED_APP.Priority], eax
  invoke GetPrivateProfileIntW, addr secBuf, szKeyIo, 2, addr g_IniPath
  mov rbx, [pApp]
  mov [rbx + TRACKED_APP.IoPriority], eax
  invoke GetPrivateProfileIntW, addr secBuf, szKeyEco, 0, addr g_IniPath
  mov rbx, [pApp]
  mov [rbx + TRACKED_APP.EfficiencyMode], eax
  invoke GetPrivateProfileIntW, addr secBuf, szKeyAwake, 0, addr g_IniPath
  mov rbx, [pApp]
  mov [rbx + TRACKED_APP.PreventSleep], eax
  invoke GetPrivateProfileIntW, addr secBuf, szKeyMaxRam, 0, addr g_IniPath
  mov rbx, [pApp]
  mov [rbx + TRACKED_APP.AutoTrimMb], eax
  invoke GetPrivateProfileStringW, addr secBuf, szKeyAff, szEmpty, addr hexBuf, 32, addr g_IniPath
  stdcall ParseHexU64, addr hexBuf
  mov rbx, [pApp]
  mov [rbx + TRACKED_APP.AffinityMask], rax

  inc [idx]
  jmp .loop
.done:
  ret
endp

proc SaveSettings uses rbx
  locals
    secBuf rw 16
    numBuf rw 24
    idx    dd ?
    pApp   dq ?
  endl
  invoke wsprintfW, addr numBuf, szFmtU, [g_AutoTrimEnabled]
  invoke WritePrivateProfileStringW, szSecGeneral, szKeyAutoTrim, addr numBuf, addr g_IniPath
  invoke wsprintfW, addr numBuf, szFmtU, [g_AutoTrimThreshold]
  invoke WritePrivateProfileStringW, szSecGeneral, szKeyThreshold, addr numBuf, addr g_IniPath
  invoke wsprintfW, addr numBuf, szFmtU, [g_CpuGuardEnabled]
  invoke WritePrivateProfileStringW, szSecGeneral, szKeyCpuGuard, addr numBuf, addr g_IniPath
  invoke wsprintfW, addr numBuf, szFmtU, [g_AppCount]
  invoke WritePrivateProfileStringW, szSecGeneral, szKeyCount, addr numBuf, addr g_IniPath

  mov [idx], 0
.loop:
  mov eax, [idx]
  cmp eax, [g_AppCount]
  jae .done
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx]
  mov [pApp], rbx

  invoke wsprintfW, addr secBuf, szAppSecFmt, [idx]
  mov rbx, [pApp]
  lea r8, [rbx + TRACKED_APP.Name]
  invoke WritePrivateProfileStringW, addr secBuf, szKeyName, r8, addr g_IniPath
  mov rbx, [pApp]
  lea r8, [rbx + TRACKED_APP.Path]
  invoke WritePrivateProfileStringW, addr secBuf, szKeyPath, r8, addr g_IniPath
  mov rbx, [pApp]
  invoke wsprintfW, addr numBuf, szFmtU, [rbx + TRACKED_APP.Priority]
  invoke WritePrivateProfileStringW, addr secBuf, szKeyPrio, addr numBuf, addr g_IniPath
  mov rbx, [pApp]
  invoke wsprintfW, addr numBuf, szFmtU, [rbx + TRACKED_APP.IoPriority]
  invoke WritePrivateProfileStringW, addr secBuf, szKeyIo, addr numBuf, addr g_IniPath
  mov rbx, [pApp]
  invoke wsprintfW, addr numBuf, szFmtU, [rbx + TRACKED_APP.EfficiencyMode]
  invoke WritePrivateProfileStringW, addr secBuf, szKeyEco, addr numBuf, addr g_IniPath
  mov rbx, [pApp]
  invoke wsprintfW, addr numBuf, szFmtU, [rbx + TRACKED_APP.PreventSleep]
  invoke WritePrivateProfileStringW, addr secBuf, szKeyAwake, addr numBuf, addr g_IniPath
  mov rbx, [pApp]
  invoke wsprintfW, addr numBuf, szFmtU, [rbx + TRACKED_APP.AutoTrimMb]
  invoke WritePrivateProfileStringW, addr secBuf, szKeyMaxRam, addr numBuf, addr g_IniPath
  mov rbx, [pApp]
  invoke wsprintfW, addr numBuf, szFmtHexRaw, [rbx + TRACKED_APP.AffinityMask]
  invoke WritePrivateProfileStringW, addr secBuf, szKeyAff, addr numBuf, addr g_IniPath

  inc [idx]
  jmp .loop
.done:
  mov eax, [g_AppCount]
  mov [idx], eax
.del_loop:
  mov eax, [idx]
  cmp eax, [g_PrevSavedCount]
  jae .del_done
  invoke wsprintfW, addr secBuf, szAppSecFmt, eax
  invoke WritePrivateProfileStringW, addr secBuf, 0, 0, addr g_IniPath
  inc [idx]
  jmp .del_loop
.del_done:
  mov eax, [g_AppCount]
  mov [g_PrevSavedCount], eax
  ret
endp

proc ParseHexU64 uses rsi, lpStr
  mov [lpStr], rcx
  mov rsi, [lpStr]
  xor eax, eax
  test rsi, rsi
  jz .done
  cmp word [rsi], '0'
  jne .loop
  mov cx, [rsi + 2]
  cmp cx, 'x'
  je .skip_prefix
  cmp cx, 'X'
  jne .loop
.skip_prefix:
  add rsi, 4
.loop:
  movzx ecx, word [rsi]
  test ecx, ecx
  jz .done
  cmp ecx, '0'
  jb .done
  cmp ecx, '9'
  jbe .digit
  cmp ecx, 'A'
  jb .done
  cmp ecx, 'F'
  jbe .upper
  cmp ecx, 'a'
  jb .done
  cmp ecx, 'f'
  jbe .lower
  jmp .done
.digit:
  sub ecx, '0'
  jmp .accum
.upper:
  sub ecx, ('A' - 10)
  jmp .accum
.lower:
  sub ecx, ('a' - 10)
.accum:
  shl rax, 4
  or rax, rcx
  add rsi, 2
  jmp .loop
.done:
  ret
endp
