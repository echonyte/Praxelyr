; Win32 and NT API helpers

proc IsAdministrator
  locals
    hToken    dq ?
    elevation dd ?
    retLen    dd ?
    ok        dd ?
  endl
  mov [ok], 0
  invoke GetCurrentProcess
  lea r8, [hToken]
  invoke OpenProcessToken, rax, TOKEN_QUERY, r8
  test eax, eax
  jz .no
  invoke GetTokenInformation, [hToken], TokenElevation, addr elevation, 4, addr retLen
  mov [ok], eax
  invoke CloseHandle, [hToken]
  cmp [ok], 0
  je .no
  cmp [elevation], 0
  setne al
  movzx eax, al
  ret
.no:
  xor eax, eax
  ret
endp

proc TryEnablePrivilege, lpPrivName
  locals
    hToken dq ?
    tp     TOKEN_PRIVILEGES
    result dd ?
  endl
  mov [lpPrivName], rcx
  mov [result], 0
  invoke GetCurrentProcess
  lea r8, [hToken]
  invoke OpenProcessToken, rax, TOKEN_ADJUST_PRIVILEGES or TOKEN_QUERY, r8
  test eax, eax
  jz .done
  lea r8, [tp.Luid]
  invoke LookupPrivilegeValueW, 0, [lpPrivName], r8
  test eax, eax
  jz .close
  mov [tp.PrivilegeCount], 1
  mov [tp.Attributes], SE_PRIVILEGE_ENABLED
  lea r8, [tp]
  invoke AdjustTokenPrivileges, [hToken], 0, r8, 0, 0, 0
  test eax, eax
  jz .close
  invoke GetLastError
  test eax, eax
  jnz .close
  mov [result], 1
.close:
  invoke CloseHandle, [hToken]
.done:
  mov eax, [result]
  ret
endp

proc TryGetMemoryStatus, pMemStatus
  mov [pMemStatus], rcx
  mov dword [rcx + MEMORYSTATUSEX.dwLength], sizeof.MEMORYSTATUSEX
  invoke GlobalMemoryStatusEx, rcx
  ret
endp

proc TryPurgeStandbyList
  locals
    cmd dd ?
  endl
  stdcall TryEnablePrivilege, szPrivProfile
  test eax, eax
  jz .fail
  mov [cmd], MemoryPurgeStandbyList
  lea rdx, [cmd]
  invoke NtSetSystemInformation, SystemMemoryListInformation, rdx, 4
  test eax, eax
  setz al
  movzx eax, al
  ret
.fail:
  xor eax, eax
  ret
endp

proc SetKeepAwake, enable
  mov [enable], rcx
  mov rax, [enable]
  test eax, eax
  jz .off
  invoke SetThreadExecutionState, ES_CONTINUOUS or ES_SYSTEM_REQUIRED
  ret
.off:
  invoke SetThreadExecutionState, ES_CONTINUOUS
  ret
endp

proc GetForegroundPid
  locals
    pid dd ?
  endl
  mov [pid], 0
  invoke GetForegroundWindow
  test rax, rax
  jz .done
  lea rdx, [pid]
  invoke GetWindowThreadProcessId, rax, rdx
.done:
  mov eax, [pid]
  ret
endp

proc TryQueryProcessBasics, pid, pPathBuf, pathChars, pPrivateWs
  locals
    hProc dq ?
    len   dd ?
    mem   PROCESS_MEMORY_COUNTERS_EX2
    ok    dd ?
  endl
  mov [pid], rcx
  mov [pPathBuf], rdx
  mov [pathChars], r8
  mov [pPrivateWs], r9
  mov [ok], 0
  mov rax, [pPathBuf]
  mov word [rax], 0
  mov rax, [pPrivateWs]
  mov qword [rax], 0

  invoke OpenProcess, PROCESS_QUERY_LIMITED_INFORMATION, 0, [pid]
  test rax, rax
  jz .done
  mov [hProc], rax

  mov rax, [pathChars]
  mov [len], eax
  lea r9, [len]
  invoke QueryFullProcessImageNameW, [hProc], 0, [pPathBuf], r9
  test eax, eax
  jz .mem
  mov [ok], 1

.mem:
  mov [mem.cb], sizeof.PROCESS_MEMORY_COUNTERS_EX2
  lea rdx, [mem]
  invoke K32GetProcessMemoryInfo, [hProc], rdx, sizeof.PROCESS_MEMORY_COUNTERS_EX2
  test eax, eax
  jz .close
  mov rax, [mem.PrivateWorkingSetSize]
  test rax, rax
  jnz .store_ws
  mov rax, [mem.WorkingSetSize]
.store_ws:
  mov rcx, [pPrivateWs]
  mov [rcx], rax
  mov [ok], 1

.close:
  invoke CloseHandle, [hProc]
.done:
  mov eax, [ok]
  ret
endp

proc PriorityIndexToClass, idx
  mov eax, ecx
  cmp eax, 0
  je .idle
  cmp eax, 1
  je .below
  cmp eax, 3
  je .above
  cmp eax, 4
  je .high
  mov eax, NORMAL_PRIORITY_CLASS
  ret
.idle:
  mov eax, IDLE_PRIORITY_CLASS
  ret
.below:
  mov eax, BELOW_NORMAL_PRIORITY_CLASS
  ret
.above:
  mov eax, ABOVE_NORMAL_PRIORITY_CLASS
  ret
.high:
  mov eax, HIGH_PRIORITY_CLASS
  ret
endp

proc ApplyTuningToPid uses rbx rsi rdi, pid, pApp, resetWhenDefault
  locals
    hProc     dq ?
    prioClass dd ?
    ioVal     dd ?
    curIo     dd ?
    retLen    dd ?
    ecoState  PROCESS_POWER_THROTTLING_STATE
    procAff   dq ?
    sysAff    dq ?
    targetAff dq ?
    denied    dd ?
  endl
  mov [pid], rcx
  mov [pApp], rdx
  mov [resetWhenDefault], r8
  mov [denied], 0
  mov rsi, [pApp]

  ; CPU priority
  stdcall PriorityIndexToClass, [rsi + TRACKED_APP.Priority]
  mov [prioClass], eax
  invoke OpenProcess, PROCESS_QUERY_LIMITED_INFORMATION or PROCESS_SET_INFORMATION, 0, [pid]
  test rax, rax
  jnz .got_handle
  invoke OpenProcess, PROCESS_SET_INFORMATION, 0, [pid]
  test rax, rax
  jnz .got_handle
  invoke GetLastError
  cmp eax, ERROR_ACCESS_DENIED
  jne .done
  mov [denied], 1
  jmp .done

.got_handle:
  mov [hProc], rax
  invoke GetPriorityClass, [hProc]
  test eax, eax
  jz .try_set_prio
  cmp eax, [prioClass]
  je .eco
  cmp eax, REALTIME_PRIORITY_CLASS
  jne .try_set_prio
  cmp [prioClass], HIGH_PRIORITY_CLASS
  je .eco
.try_set_prio:
  invoke SetPriorityClass, [hProc], [prioClass]
  test eax, eax
  jnz .eco
  invoke GetLastError
  cmp eax, ERROR_ACCESS_DENIED
  jne .eco
  mov [denied], 1

.eco:
  mov eax, [rsi + TRACKED_APP.EfficiencyMode]
  test eax, eax
  jnz .apply_eco
  mov rax, [resetWhenDefault]
  test eax, eax
  je .io
.apply_eco:
  mov [ecoState.Version], 1
  cmp [rsi + TRACKED_APP.EfficiencyMode], 0
  je .eco_off
  mov [ecoState.ControlMask], POWER_THROTTLING_EXECUTION_SPEED
  mov [ecoState.StateMask], POWER_THROTTLING_EXECUTION_SPEED
  jmp .eco_call
.eco_off:
  mov [ecoState.ControlMask], 0
  mov [ecoState.StateMask], 0
.eco_call:
  lea r8, [ecoState]
  invoke SetProcessInformation, [hProc], ProcessPowerThrottling, r8, sizeof.PROCESS_POWER_THROTTLING_STATE

.io:
  mov eax, [rsi + TRACKED_APP.IoPriority]
  mov [ioVal], eax
  cmp eax, 2
  jne .apply_io
  mov rax, [resetWhenDefault]
  test eax, eax
  je .affinity
.apply_io:
  cmp eax, 3
  jl .io_query
  stdcall TryEnablePrivilege, szPrivBasePrio
.io_query:
  invoke NtQueryInformationProcess, [hProc], ProcessIoPriority, addr curIo, 4, addr retLen
  test eax, eax
  jnz .io_set
  mov eax, [curIo]
  cmp eax, [ioVal]
  je .affinity
.io_set:
  lea r8, [ioVal]
  invoke NtSetInformationProcess, [hProc], ProcessIoPriority, r8, 4
  cmp eax, STATUS_ACCESS_DENIED
  je .io_denied
  cmp eax, STATUS_PRIVILEGE_NOT_HELD
  jne .affinity
.io_denied:
  mov [denied], 1

.affinity:
  mov rax, [rsi + TRACKED_APP.AffinityMask]
  test rax, rax
  jnz .apply_aff
  mov rax, [resetWhenDefault]
  test eax, eax
  je .close
.apply_aff:
  lea rdx, [procAff]
  lea r8, [sysAff]
  invoke GetProcessAffinityMask, [hProc], rdx, r8
  test eax, eax
  jz .close
  mov rax, [rsi + TRACKED_APP.AffinityMask]
  test rax, rax
  jnz .mask_aff
  mov rax, [sysAff]
  jmp .check_aff
.mask_aff:
  and rax, [sysAff]
  test rax, rax
  jz .close
.check_aff:
  mov [targetAff], rax
  cmp rax, [procAff]
  je .close
  invoke SetProcessAffinityMask, [hProc], rax
  test eax, eax
  jnz .close
  invoke GetLastError
  cmp eax, ERROR_ACCESS_DENIED
  jne .close
  mov [denied], 1

.close:
  invoke CloseHandle, [hProc]
.done:
  mov eax, [denied]
  ret
endp

proc SuspendOrResumePid, pid, doSuspend
  locals
    hProc dq ?
    ok    dd ?
  endl
  mov [pid], rcx
  mov [doSuspend], rdx
  mov [ok], 0
  invoke OpenProcess, PROCESS_SUSPEND_RESUME, 0, [pid]
  test rax, rax
  jz .done
  mov [hProc], rax
  mov rax, [doSuspend]
  test eax, eax
  je .resume
  invoke NtSuspendProcess, [hProc]
  jmp .check
.resume:
  invoke NtResumeProcess, [hProc]
.check:
  test eax, eax
  setz al
  movzx eax, al
  mov [ok], eax
  invoke CloseHandle, [hProc]
.done:
  mov eax, [ok]
  ret
endp

proc TrimWorkingSetPid, pid
  locals
    hProc dq ?
    ok    dd ?
  endl
  mov [pid], rcx
  mov [ok], 0
  invoke OpenProcess, PROCESS_QUERY_LIMITED_INFORMATION or PROCESS_SET_QUOTA, 0, [pid]
  test rax, rax
  jz .done
  mov [hProc], rax
  invoke K32EmptyWorkingSet, [hProc]
  mov [ok], eax
  invoke CloseHandle, [hProc]
.done:
  mov eax, [ok]
  ret
endp

proc TrimBackgroundProcesses
  locals
    hSnap     dq ?
    pe        PROCESSENTRY32W
    selfPid   dd ?
    fgPid     dd ?
    selfSess  dd ?
    procSess  dd ?
    hProc     dq ?
    count     dd ?
    standbyOk dd ?
  endl
  ; Purge stale standby cache BEFORE trimming background working sets.
  stdcall TryPurgeStandbyList
  mov [standbyOk], eax
  mov [count], 0

  invoke GetCurrentProcessId
  mov [selfPid], eax
  lea rdx, [selfSess]
  invoke ProcessIdToSessionId, eax, rdx
  stdcall GetForegroundPid
  mov [fgPid], eax

  invoke CreateToolhelp32Snapshot, TH32CS_SNAPPROCESS, 0
  cmp rax, -1
  je .done
  mov [hSnap], rax

  mov [pe.dwSize], sizeof.PROCESSENTRY32W
  lea rdx, [pe]
  invoke Process32FirstW, [hSnap], rdx
  test eax, eax
  jz .close_snap

.loop:
  mov eax, [pe.th32ProcessID]
  cmp eax, 0
  je .next
  cmp eax, 4
  je .next
  cmp eax, [selfPid]
  je .next
  cmp eax, [fgPid]
  je .next

  lea rdx, [procSess]
  invoke ProcessIdToSessionId, eax, rdx
  test eax, eax
  jz .next
  cmp [procSess], 0
  je .next
  mov eax, [procSess]
  cmp eax, [selfSess]
  jne .next

  lea rcx, [pe.szExeFile]
  stdcall IsProtectedProcessName, rcx
  test eax, eax
  jnz .next

  invoke OpenProcess, PROCESS_QUERY_LIMITED_INFORMATION or PROCESS_SET_QUOTA, 0, [pe.th32ProcessID]
  test rax, rax
  jz .next
  mov [hProc], rax

  invoke GetPriorityClass, [hProc]
  cmp eax, ABOVE_NORMAL_PRIORITY_CLASS
  je .close_proc
  cmp eax, HIGH_PRIORITY_CLASS
  je .close_proc
  cmp eax, REALTIME_PRIORITY_CLASS
  je .close_proc

  invoke K32EmptyWorkingSet, [hProc]
  test eax, eax
  jz .close_proc
  inc [count]

.close_proc:
  invoke CloseHandle, [hProc]
.next:
  lea rdx, [pe]
  invoke Process32NextW, [hSnap], rdx
  test eax, eax
  jnz .loop

.close_snap:
  invoke CloseHandle, [hSnap]
.done:
  mov eax, [count]
  mov edx, [standbyOk]
  ret
endp

proc IsProtectedProcessName, lpName
  mov [lpName], rcx
  invoke lstrcmpiW, [lpName], szProtDwm
  test eax, eax
  jz .yes
  invoke lstrcmpiW, [lpName], szProtCsrss
  test eax, eax
  jz .yes
  invoke lstrcmpiW, [lpName], szProtExplorer
  test eax, eax
  jz .yes
  invoke lstrcmpiW, [lpName], szProtAudio
  test eax, eax
  jz .yes
  invoke lstrcmpiW, [lpName], szProtSvchost
  test eax, eax
  jz .yes
  invoke lstrcmpiW, [lpName], szProtWinlogon
  test eax, eax
  jz .yes
  invoke lstrcmpiW, [lpName], szProtLsass
  test eax, eax
  jz .yes
  invoke lstrcmpiW, [lpName], szProtServices
  test eax, eax
  jz .yes
  xor eax, eax
  ret
.yes:
  mov eax, 1
  ret
endp

proc QueryCpuTopology uses rbx rsi rdi
  locals
    retLen   dd ?
    hHeap    dq ?
    pBuf     dq ?
    offset   dd ?
    rel      dd ?
    recSize  dd ?
    eff      db ?
    minEff   db ?
    maxEff   db ?
    grpCount dw ?
    mask     dq ?
    physMask dq ?
    pMask    dq ?
    eMask    dq ?
  endl
  mov [g_PhysMask], 0
  mov [g_PCoreMask], 0
  mov [g_ECoreMask], 0
  mov [physMask], 0
  mov [pMask], 0
  mov [eMask], 0
  mov [minEff], 255
  mov [maxEff], 0
  mov [retLen], 0

  lea r8, [retLen]
  invoke GetLogicalProcessorInformationEx, RelationAll, 0, r8
  mov eax, [retLen]
  test eax, eax
  jz .done

  invoke GetProcessHeap
  mov [hHeap], rax
  mov r8d, [retLen]
  invoke HeapAlloc, [hHeap], 8, r8
  test rax, rax
  jz .done
  mov [pBuf], rax

  lea r8, [retLen]
  invoke GetLogicalProcessorInformationEx, RelationAll, [pBuf], r8
  test eax, eax
  jz .free

  ; Pass 1: find PhysicalMask and min/max EfficiencyClass
  mov [offset], 0
.pass1:
  mov eax, [offset]
  add eax, 8
  cmp eax, [retLen]
  ja .pass2_init

  mov rbx, [pBuf]
  mov ecx, [offset]
  add rbx, rcx
  mov eax, [rbx]
  mov [rel], eax
  mov eax, [rbx + 4]
  mov [recSize], eax
  cmp eax, 8
  jbe .pass2_init
  mov edx, [offset]
  add edx, eax
  cmp edx, [retLen]
  ja .pass2_init

  cmp [rel], RelationProcessorCore
  jne .p1_next
  mov al, [rbx + 9] ; EfficiencyClass
  mov [eff], al
  cmp al, [minEff]
  jae .no_min
  mov [minEff], al
.no_min:
  cmp al, [maxEff]
  jbe .no_max
  mov [maxEff], al
.no_max:
  movzx ecx, word [rbx + 30] ; GroupCount
  test ecx, ecx
  jz .p1_next
  movzx edx, word [rbx + 40] ; Group == 0
  test edx, edx
  jnz .p1_next
  mov rax, [rbx + 32] ; Mask
  test rax, rax
  jz .p1_next
  ; isolate lowest set bit: mask & -mask
  mov rcx, rax
  neg rcx
  and rax, rcx
  or [physMask], rax

.p1_next:
  mov eax, [recSize]
  add [offset], eax
  jmp .pass1

.pass2_init:
  mov al, [maxEff]
  cmp al, [minEff]
  jbe .store

  ; Pass 2: build P-core / E-core masks
  mov [offset], 0
.pass2:
  mov eax, [offset]
  add eax, 8
  cmp eax, [retLen]
  ja .store
  mov rbx, [pBuf]
  mov ecx, [offset]
  add rbx, rcx
  mov eax, [rbx]
  mov [rel], eax
  mov eax, [rbx + 4]
  mov [recSize], eax
  cmp eax, 8
  jbe .store
  mov edx, [offset]
  add edx, eax
  cmp edx, [retLen]
  ja .store
  cmp [rel], RelationProcessorCore
  jne .p2_next
  movzx ecx, word [rbx + 30]
  test ecx, ecx
  jz .p2_next
  movzx edx, word [rbx + 40]
  test edx, edx
  jnz .p2_next
  mov rax, [rbx + 32]
  test rax, rax
  jz .p2_next
  mov cl, [rbx + 9]
  cmp cl, [maxEff]
  je .add_p
  or [eMask], rax
  jmp .p2_next
.add_p:
  or [pMask], rax
.p2_next:
  mov eax, [recSize]
  add [offset], eax
  jmp .pass2

.store:
  mov rax, [physMask]
  mov [g_PhysMask], rax
  mov rax, [pMask]
  mov [g_PCoreMask], rax
  mov rax, [eMask]
  mov [g_ECoreMask], rax

.free:
  invoke GetProcessHeap
  invoke HeapFree, rax, 0, [pBuf]
.done:
  ret
endp

proc EnumPowerPlans uses rbx rsi rdi
  locals
    pActive  dq ?
    guidBuf  rb 16
    bufSize  dd ?
    nameSize dd ?
    idx      dd ?
    active   rb 16
    cnt      dd ?
  endl
  mov [g_PowerPlanCount], 0
  mov [g_ActivePlanIdx], -1
  mov [pActive], 0
  mov [cnt], 0
  mov qword [active], 0
  mov qword [active + 8], 0

  lea rdx, [pActive]
  invoke PowerGetActiveScheme, 0, rdx
  test eax, eax
  jnz .enum_start
  mov rsi, [pActive]
  test rsi, rsi
  jz .enum_start
  lea rdi, [active]
  mov rax, [rsi]
  mov [rdi], rax
  mov rax, [rsi + 8]
  mov [rdi + 8], rax
  invoke LocalFree, [pActive]

.enum_start:
  mov [idx], 0
.enum_loop:
  cmp [cnt], MAX_POWER_PLANS
  jae .done
  mov [bufSize], 16
  invoke PowerEnumerate, 0, 0, 0, ACCESS_SCHEME, [idx], addr guidBuf, addr bufSize
  test eax, eax
  jnz .done

  ; Compute destination POWER_PLAN_ITEM pointer
  mov eax, [cnt]
  imul rbx, rax, sizeof.POWER_PLAN_ITEM
  lea rbx, [g_PowerPlans + rbx]

  ; Copy GUID
  lea rsi, [guidBuf]
  mov rax, [rsi]
  mov qword [rbx + POWER_PLAN_ITEM.Id], rax
  mov rax, [rsi + 8]
  mov qword [rbx + POWER_PLAN_ITEM.Id + 8], rax

  ; Compare with active GUID
  lea rsi, [active]
  cmp rax, [rsi + 8]
  jne .read_name
  mov rax, qword [rbx + POWER_PLAN_ITEM.Id]
  cmp rax, [rsi]
  jne .read_name
  mov eax, [cnt]
  mov [g_ActivePlanIdx], eax

.read_name:
  mov word [rbx + POWER_PLAN_ITEM.Name], 0
  mov [nameSize], 254
  invoke PowerReadFriendlyName, 0, addr rbx + POWER_PLAN_ITEM.Id, 0, 0, addr rbx + POWER_PLAN_ITEM.Name, addr nameSize

  inc [cnt]
  inc [idx]
  jmp .enum_loop

.done:
  mov eax, [cnt]
  mov [g_PowerPlanCount], eax
  ret
endp

proc SetStartupEnabled uses rbx, enable
  locals
    hKey    dq ?
    exeBuf  rw 260
    cmdBuf  rw 280
    cmdLen  dd ?
    ok      dd ?
  endl
  mov [enable], rcx
  mov [ok], 0
  invoke RegOpenKeyExW, HKEY_CURRENT_USER, szRunKey, 0, KEY_SET_VALUE, addr hKey
  test eax, eax
  jnz .done

  mov rax, [enable]
  test eax, eax
  je .delete
  invoke GetModuleFileNameW, 0, addr exeBuf, 260
  invoke wsprintfW, addr cmdBuf, szStartupFmt, addr exeBuf
  add eax, 1
  shl eax, 1
  mov [cmdLen], eax
  invoke RegSetValueExW, [hKey], szAppName, 0, REG_SZ, addr cmdBuf, [cmdLen]
  test eax, eax
  setz al
  movzx eax, al
  mov [ok], eax
  jmp .close

.delete:
  invoke RegDeleteValueW, [hKey], szAppName
  test eax, eax
  setz al
  movzx eax, al
  mov [ok], eax

.close:
  invoke RegCloseKey, [hKey]
.done:
  mov eax, [ok]
  ret
endp

proc IsStartupEnabled
  locals
    hKey   dq ?
    valBuf rw 280
    valLen dd ?
    ok     dd ?
  endl
  mov [ok], 0
  invoke RegOpenKeyExW, HKEY_CURRENT_USER, szRunKey, 0, KEY_READ, addr hKey
  test eax, eax
  jnz .done

  mov [valLen], 560
  invoke RegQueryValueExW, [hKey], szAppName, 0, 0, addr valBuf, addr valLen
  test eax, eax
  setz al
  movzx eax, al
  mov [ok], eax
  invoke RegCloseKey, [hKey]
.done:
  mov eax, [ok]
  ret
endp

proc HasMinimizedArg uses rsi rdi
  invoke GetCommandLineW
  test rax, rax
  jz .no
  mov rsi, rax
.scan:
  mov ax, [rsi]
  test ax, ax
  jz .no
  cmp ax, '-'
  jne .next
  lea rdi, [szArgMinimized]
  push rsi
.cmp_loop:
  mov cx, [rdi]
  test cx, cx
  jz .found
  mov dx, [rsi]
  test dx, dx
  jz .mismatch
  cmp dx, 'A'
  jb .no_lower
  cmp dx, 'Z'
  ja .no_lower
  add dx, 32
.no_lower:
  cmp dx, cx
  jne .mismatch
  add rsi, 2
  add rdi, 2
  jmp .cmp_loop
.mismatch:
  pop rsi
.next:
  add rsi, 2
  jmp .scan
.found:
  pop rsi
  mov eax, 1
  ret
.no:
  xor eax, eax
  ret
endp

proc MaxRamIndexToMb, idx
  mov eax, ecx
  cmp eax, 1
  je .m256
  cmp eax, 2
  je .m512
  cmp eax, 3
  je .m1024
  cmp eax, 4
  je .m2048
  cmp eax, 5
  je .m4096
  xor eax, eax
  ret
.m256:
  mov eax, 256
  ret
.m512:
  mov eax, 512
  ret
.m1024:
  mov eax, 1024
  ret
.m2048:
  mov eax, 2048
  ret
.m4096:
  mov eax, 4096
  ret
endp

proc MaxRamMbToIndex, mb
  mov eax, ecx
  cmp eax, 256
  je .i1
  cmp eax, 512
  je .i2
  cmp eax, 1024
  je .i3
  cmp eax, 2048
  je .i4
  cmp eax, 4096
  je .i5
  xor eax, eax
  ret
.i1:
  mov eax, 1
  ret
.i2:
  mov eax, 2
  ret
.i3:
  mov eax, 3
  ret
.i4:
  mov eax, 4
  ret
.i5:
  mov eax, 5
  ret
endp
