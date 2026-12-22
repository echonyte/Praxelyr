; CPU guard and Calm mode

proc IsTrackedAppName uses rbx, lpName
  locals
    idx dd ?
  endl
  mov [lpName], rcx
  mov [idx], 0
.loop:
  mov eax, [idx]
  cmp eax, [g_AppCount]
  jae .no
  imul rbx, rax, sizeof.TRACKED_APP
  lea rbx, [g_Apps + rbx + TRACKED_APP.Name]
  invoke lstrcmpiW, [lpName], rbx
  test eax, eax
  jz .yes
  inc [idx]
  jmp .loop
.yes:
  mov eax, 1
  ret
.no:
  xor eax, eax
  ret
endp

proc GuardRestrainPid, pid, pOrigPrio
  locals
    hProc    dq ?
    orig     dd ?
    ecoState PROCESS_POWER_THROTTLING_STATE
    ok       dd ?
  endl
  mov [pid], rcx
  mov [pOrigPrio], rdx
  mov [ok], 0
  invoke OpenProcess, PROCESS_QUERY_LIMITED_INFORMATION or PROCESS_SET_INFORMATION, 0, [pid]
  test rax, rax
  jz .done
  mov [hProc], rax

  invoke GetPriorityClass, [hProc]
  test eax, eax
  jz .close
  cmp eax, ABOVE_NORMAL_PRIORITY_CLASS
  je .close
  cmp eax, HIGH_PRIORITY_CLASS
  je .close
  cmp eax, REALTIME_PRIORITY_CLASS
  je .close
  mov [orig], eax

  invoke SetPriorityClass, [hProc], BELOW_NORMAL_PRIORITY_CLASS
  test eax, eax
  jz .close

  mov [ecoState.Version], 1
  mov [ecoState.ControlMask], POWER_THROTTLING_EXECUTION_SPEED
  mov [ecoState.StateMask], POWER_THROTTLING_EXECUTION_SPEED
  invoke SetProcessInformation, [hProc], ProcessPowerThrottling, addr ecoState, sizeof.PROCESS_POWER_THROTTLING_STATE

  mov rcx, [pOrigPrio]
  mov eax, [orig]
  mov [rcx], eax
  mov [ok], 1

.close:
  invoke CloseHandle, [hProc]
.done:
  mov eax, [ok]
  ret
endp

proc GuardRestorePid, pid, origPrio, expectedStart
  locals
    hProc    dq ?
    ecoState PROCESS_POWER_THROTTLING_STATE
    ok       dd ?
    ftCreate dq ?
    ftExit   dq ?
    ftKernel dq ?
    ftUser   dq ?
  endl
  mov [pid], rcx
  mov [origPrio], rdx
  mov [expectedStart], r8
  mov [ok], 0
  invoke OpenProcess, PROCESS_QUERY_LIMITED_INFORMATION or PROCESS_SET_INFORMATION, 0, [pid]
  test rax, rax
  jz .done
  mov [hProc], rax

  ; PID reuse guard: only touch the process if its creation time still matches
  cmp [expectedStart], 0
  je .restore
  invoke GetProcessTimes, [hProc], addr ftCreate, addr ftExit, addr ftKernel, addr ftUser
  test eax, eax
  jz .close
  mov rax, [ftCreate]
  cmp rax, [expectedStart]
  jne .close

.restore:
  cmp dword [origPrio], 0
  je .clear_eco
  invoke SetPriorityClass, [hProc], dword [origPrio]

.clear_eco:
  mov [ecoState.Version], 1
  mov [ecoState.ControlMask], 0
  mov [ecoState.StateMask], 0
  invoke SetProcessInformation, [hProc], ProcessPowerThrottling, addr ecoState, sizeof.PROCESS_POWER_THROTTLING_STATE
  mov [ok], 1

.close:
  invoke CloseHandle, [hProc]
.done:
  mov eax, [ok]
  ret
endp

proc CpuGuardReleasePid uses rbx, pid
  locals
    idx dd ?
  endl
  mov [pid], rcx
  mov eax, dword [pid]
  test eax, eax
  jz .done
  mov [idx], 0
.loop:
  mov eax, [idx]
  cmp eax, MAX_GUARD_PROCS
  jae .done
  imul rbx, rax, sizeof.GUARD_ENTRY
  lea rbx, [g_GuardEntries + rbx]
  mov ecx, [rbx + GUARD_ENTRY.Pid]
  cmp ecx, dword [pid]
  jne .next
  cmp [rbx + GUARD_ENTRY.Restrained], 0
  je .done
  stdcall GuardRestorePid, ecx, [rbx + GUARD_ENTRY.OrigPrio], [rbx + GUARD_ENTRY.StartTime]
  mov [rbx + GUARD_ENTRY.Restrained], 0
  mov [rbx + GUARD_ENTRY.HighTicks], 0
  mov [rbx + GUARD_ENTRY.LowTicks], 0
  cmp [g_GuardRestrainedCount], 0
  je .done
  dec [g_GuardRestrainedCount]
  jmp .done
.next:
  inc [idx]
  jmp .loop
.done:
  ret
endp

proc CpuGuardReleaseAll uses rbx
  locals
    idx dd ?
  endl
  mov [idx], 0
.loop:
  mov eax, [idx]
  cmp eax, MAX_GUARD_PROCS
  jae .done
  imul rbx, rax, sizeof.GUARD_ENTRY
  lea rbx, [g_GuardEntries + rbx]
  cmp [rbx + GUARD_ENTRY.Restrained], 0
  je .clear
  stdcall GuardRestorePid, [rbx + GUARD_ENTRY.Pid], [rbx + GUARD_ENTRY.OrigPrio], [rbx + GUARD_ENTRY.StartTime]
.clear:
  mov [rbx + GUARD_ENTRY.Pid], 0
  mov [rbx + GUARD_ENTRY.StartTime], 0
  mov [rbx + GUARD_ENTRY.SeenGen], 0
  mov [rbx + GUARD_ENTRY.PrevCpu], 0
  mov [rbx + GUARD_ENTRY.HighTicks], 0
  mov [rbx + GUARD_ENTRY.LowTicks], 0
  mov [rbx + GUARD_ENTRY.Restrained], 0
  mov [rbx + GUARD_ENTRY.OrigPrio], 0
  inc [idx]
  jmp .loop
.done:
  mov [g_GuardRestrainedCount], 0
  mov [g_GuardLastTick], 0
  ret
endp

proc CpuGuardTick uses rbx rsi rdi
  locals
    nowTick   dq ?
    elapsedMs dq ?
    denom     dq ?
    hSnap     dq ?
    pe        PROCESSENTRY32W
    selfPid   dd ?
    selfSess  dd ?
    procSess  dd ?
    fgPid     dd ?
    hProc     dq ?
    ftCreate  dq ?
    ftExit    dq ?
    ftKernel  dq ?
    ftUser    dq ?
    curCpu    dq ?
    deltaCpu  dq ?
    pct       dd ?
    thrPct    dd ?
    thrTicks  dd ?
    idx       dd ?
    freeIdx   dd ?
    curPid    dd ?
    origPrio  dd ?
    restCnt   dd ?
    hintBuf   rw 64
  endl
  cmp [g_Paused], 0
  jne .disabled
  cmp [g_CpuGuardEnabled], 0
  jne .active
  cmp [g_CalmActive], 0
  je .disabled

.active:
  invoke GetTickCount64
  mov [nowTick], rax
  mov rcx, [g_GuardLastTick]
  test rcx, rcx
  jz .first_tick
  sub rax, rcx
  cmp rax, 200
  jae .elapsed_ok
  mov rax, 200
  jmp .elapsed_ok
.first_tick:
  mov rax, 2000
.elapsed_ok:
  mov [elapsedMs], rax
  mov rcx, [nowTick]
  mov [g_GuardLastTick], rcx

  ; denom = elapsedMs * 10000 * g_CpuCount (100ns units across all logical CPUs)
  mov rax, [elapsedMs]
  mov ecx, 10000
  mul rcx
  mov ecx, [g_CpuCount]
  test ecx, ecx
  jnz .cpu_ok
  mov ecx, 1
.cpu_ok:
  mul rcx
  test rax, rax
  jnz .denom_ok
  mov rax, 1
.denom_ok:
  mov [denom], rax

  ; Thresholds: Calm mode = 10% for 1 tick; CPU guard = 22% for 2 ticks
  cmp [g_CalmActive], 0
  je .thr_guard
  mov [thrPct], 10
  mov [thrTicks], 1
  jmp .prep_snap
.thr_guard:
  mov [thrPct], 22
  mov [thrTicks], 2

.prep_snap:
  inc [g_GuardGen]
  invoke GetCurrentProcessId
  mov [selfPid], eax
  mov [selfSess], 0
  invoke ProcessIdToSessionId, [selfPid], addr selfSess
  stdcall GetForegroundPid
  mov [fgPid], eax
  test eax, eax
  jz .do_snap
  stdcall CpuGuardReleasePid, [fgPid]

.do_snap:
  invoke CreateToolhelp32Snapshot, TH32CS_SNAPPROCESS, 0
  cmp rax, -1
  je .sweep
  mov [hSnap], rax

  mov [pe.dwSize], sizeof.PROCESSENTRY32W
  invoke Process32FirstW, [hSnap], addr pe
  test eax, eax
  jz .close_snap

.proc_loop:
  mov eax, [pe.th32ProcessID]
  mov [curPid], eax
  cmp eax, 0
  je .next_proc
  cmp eax, 4
  je .next_proc
  cmp eax, [selfPid]
  je .next_proc
  cmp eax, [fgPid]
  je .next_proc

  mov [procSess], 0
  invoke ProcessIdToSessionId, [curPid], addr procSess
  test eax, eax
  jz .next_proc
  cmp [procSess], 0
  je .next_proc
  mov eax, [procSess]
  cmp eax, [selfSess]
  jne .next_proc

  stdcall IsProtectedProcessName, addr pe.szExeFile
  test eax, eax
  jnz .next_proc

  stdcall IsTrackedAppName, addr pe.szExeFile
  test eax, eax
  jnz .next_proc

  invoke OpenProcess, PROCESS_QUERY_LIMITED_INFORMATION, 0, [curPid]
  test rax, rax
  jz .next_proc
  mov [hProc], rax

  mov [ftKernel], 0
  mov [ftUser], 0
  invoke GetProcessTimes, [hProc], addr ftCreate, addr ftExit, addr ftKernel, addr ftUser
  mov esi, eax
  invoke CloseHandle, [hProc]
  test esi, esi
  jz .next_proc

  mov rax, [ftKernel]
  add rax, [ftUser]
  mov [curCpu], rax

  ; Find existing entry or free slot
  mov [idx], 0
  mov [freeIdx], -1
.find_loop:
  mov eax, [idx]
  cmp eax, MAX_GUARD_PROCS
  jae .find_done
  imul rbx, rax, sizeof.GUARD_ENTRY
  lea rbx, [g_GuardEntries + rbx]
  mov ecx, [rbx + GUARD_ENTRY.Pid]
  cmp ecx, [curPid]
  je .found_entry
  test ecx, ecx
  jnz .find_next
  cmp [freeIdx], -1
  jne .find_next
  mov [freeIdx], eax
.find_next:
  inc [idx]
  jmp .find_loop

.find_done:
  mov eax, [freeIdx]
  cmp eax, -1
  je .next_proc
  imul rbx, rax, sizeof.GUARD_ENTRY
  lea rbx, [g_GuardEntries + rbx]
  mov ecx, [curPid]
  mov [rbx + GUARD_ENTRY.Pid], ecx
  mov ecx, [g_GuardGen]
  mov [rbx + GUARD_ENTRY.SeenGen], ecx
  mov rax, [ftCreate]
  mov [rbx + GUARD_ENTRY.StartTime], rax
  mov rax, [curCpu]
  mov [rbx + GUARD_ENTRY.PrevCpu], rax
  mov [rbx + GUARD_ENTRY.HighTicks], 0
  mov [rbx + GUARD_ENTRY.LowTicks], 0
  mov [rbx + GUARD_ENTRY.Restrained], 0
  mov [rbx + GUARD_ENTRY.OrigPrio], 0
  jmp .next_proc

.found_entry:
  mov ecx, [g_GuardGen]
  mov [rbx + GUARD_ENTRY.SeenGen], ecx
  mov rax, [ftCreate]
  cmp rax, [rbx + GUARD_ENTRY.StartTime]
  je .same_proc
  ; PID was reused by a different process: reset the slot, never restore
  mov [rbx + GUARD_ENTRY.StartTime], rax
  mov rax, [curCpu]
  mov [rbx + GUARD_ENTRY.PrevCpu], rax
  mov [rbx + GUARD_ENTRY.HighTicks], 0
  mov [rbx + GUARD_ENTRY.LowTicks], 0
  mov [rbx + GUARD_ENTRY.Restrained], 0
  mov [rbx + GUARD_ENTRY.OrigPrio], 0
  jmp .next_proc
.same_proc:
  mov rax, [curCpu]
  mov rcx, [rbx + GUARD_ENTRY.PrevCpu]
  mov [rbx + GUARD_ENTRY.PrevCpu], rax
  cmp rax, rcx
  jb .next_proc
  sub rax, rcx
  mov [deltaCpu], rax

  ; pct = (deltaCpu * 100) / denom
  mov rax, [deltaCpu]
  mov ecx, 100
  mul rcx
  div [denom]
  mov [pct], eax

  cmp [rbx + GUARD_ENTRY.Restrained], 0
  jne .is_restrained

  ; Check restrain threshold
  mov eax, [pct]
  cmp eax, [thrPct]
  jb .reset_high
  inc [rbx + GUARD_ENTRY.HighTicks]
  mov [rbx + GUARD_ENTRY.LowTicks], 0
  mov eax, [rbx + GUARD_ENTRY.HighTicks]
  cmp eax, [thrTicks]
  jb .next_proc
  stdcall GuardRestrainPid, [curPid], addr origPrio
  test eax, eax
  jz .next_proc
  mov [rbx + GUARD_ENTRY.Restrained], 1
  mov eax, [origPrio]
  mov [rbx + GUARD_ENTRY.OrigPrio], eax
  mov [rbx + GUARD_ENTRY.HighTicks], 0
  jmp .next_proc

.reset_high:
  mov [rbx + GUARD_ENTRY.HighTicks], 0
  jmp .next_proc

.is_restrained:
  mov eax, [pct]
  cmp eax, 10
  jae .reset_low
  inc [rbx + GUARD_ENTRY.LowTicks]
  cmp [rbx + GUARD_ENTRY.LowTicks], 2
  jb .next_proc
  stdcall GuardRestorePid, [curPid], [rbx + GUARD_ENTRY.OrigPrio], [rbx + GUARD_ENTRY.StartTime]
  mov [rbx + GUARD_ENTRY.Restrained], 0
  mov [rbx + GUARD_ENTRY.HighTicks], 0
  mov [rbx + GUARD_ENTRY.LowTicks], 0
  jmp .next_proc

.reset_low:
  mov [rbx + GUARD_ENTRY.LowTicks], 0

.next_proc:
  invoke Process32NextW, [hSnap], addr pe
  test eax, eax
  jnz .proc_loop

.close_snap:
  invoke CloseHandle, [hSnap]

.sweep:
  mov [restCnt], 0
  mov [idx], 0
.sweep_loop:
  mov eax, [idx]
  cmp eax, MAX_GUARD_PROCS
  jae .sweep_done
  imul rbx, rax, sizeof.GUARD_ENTRY
  lea rbx, [g_GuardEntries + rbx]
  cmp [rbx + GUARD_ENTRY.Pid], 0
  je .sweep_next
  mov ecx, [rbx + GUARD_ENTRY.SeenGen]
  cmp ecx, [g_GuardGen]
  je .sweep_alive
  mov [rbx + GUARD_ENTRY.Pid], 0
  mov [rbx + GUARD_ENTRY.StartTime], 0
  mov [rbx + GUARD_ENTRY.Restrained], 0
  mov [rbx + GUARD_ENTRY.HighTicks], 0
  mov [rbx + GUARD_ENTRY.LowTicks], 0
  jmp .sweep_next
.sweep_alive:
  cmp [rbx + GUARD_ENTRY.Restrained], 0
  je .sweep_next
  inc [restCnt]
.sweep_next:
  inc [idx]
  jmp .sweep_loop

.sweep_done:
  mov eax, [restCnt]
  mov [g_GuardRestrainedCount], eax
  cmp [g_CalmActive], 0
  je .hint_guard
  cmp [g_LastHintCode], -2
  je .hint_ret
  mov [g_LastHintCode], -2
  invoke SetWindowTextW, [g_hLblModeHint], szHintCalmOn
  ret
.hint_guard:
  cmp [g_GuardRestrainedCount], 0
  je .hint_clear
  mov eax, [g_GuardRestrainedCount]
  cmp eax, [g_LastHintCode]
  je .hint_ret
  mov [g_LastHintCode], eax
  invoke wsprintfW, addr hintBuf, szHintGuardingFmt, eax
  invoke SetWindowTextW, [g_hLblModeHint], addr hintBuf
  ret
.hint_clear:
  cmp [g_LastHintCode], 0
  je .hint_ret
  mov [g_LastHintCode], 0
  invoke SetWindowTextW, [g_hLblModeHint], szEmpty
.hint_ret:
  ret

.disabled:
  stdcall CpuGuardReleaseAll
  cmp [g_LastHintCode], 0
  je .hint_ret
  mov [g_LastHintCode], 0
  invoke SetWindowTextW, [g_hLblModeHint], szEmpty
  ret
endp

; action: 0 = TrimWorkingSet, 1 = Suspend, 2 = Resume
proc ForEachAppPidAction uses rbx, pApp, action
  locals
    hSnap dq ?
    pe    PROCESSENTRY32W
    count dd ?
  endl
  mov [pApp], rcx
  mov [action], rdx
  mov [count], 0
  invoke CreateToolhelp32Snapshot, TH32CS_SNAPPROCESS, 0
  cmp rax, -1
  je .done
  mov [hSnap], rax
  mov [pe.dwSize], sizeof.PROCESSENTRY32W
  invoke Process32FirstW, [hSnap], addr pe
  test eax, eax
  jz .close

.loop:
  mov eax, [pe.th32ProcessID]
  cmp eax, 0
  je .next
  cmp eax, 4
  je .next
  mov rbx, [pApp]
  lea rdx, [rbx + TRACKED_APP.Name]
  invoke lstrcmpiW, addr pe.szExeFile, rdx
  test eax, eax
  jnz .next

  mov rax, [action]
  cmp eax, 0
  je .do_trim
  cmp eax, 1
  je .do_suspend
  cmp eax, 2
  je .do_resume
  jmp .next

.do_trim:
  stdcall TrimWorkingSetPid, [pe.th32ProcessID]
  test eax, eax
  jz .next
  inc [count]
  jmp .next

.do_suspend:
  stdcall SuspendOrResumePid, [pe.th32ProcessID], 1
  test eax, eax
  jz .next
  inc [count]
  jmp .next

.do_resume:
  stdcall SuspendOrResumePid, [pe.th32ProcessID], 0
  test eax, eax
  jz .next
  inc [count]

.next:
  invoke Process32NextW, [hSnap], addr pe
  test eax, eax
  jnz .loop

.close:
  invoke CloseHandle, [hSnap]
.done:
  mov eax, [count]
  ret
endp
