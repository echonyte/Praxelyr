; Win32/NT constants, structs and control IDs

; Palette (RGB -> COLORREF = 0x00BBGGRR)
CLR_WINDOW_BG       = 0x001E1E1E
CLR_SURFACE_BG      = 0x00262525
CLR_HEADER_BG       = 0x002D2D2D
CLR_CONTROL_BG      = 0x002D2D2D
CLR_CONTROL_HOVER   = 0x003C3C3C
CLR_CONTROL_PRESS   = 0x004A4A4A
CLR_ROW_SELECTED    = 0x003D3737
CLR_BORDER          = 0x003C3C3C
CLR_BORDER_FOCUS    = 0x00686868
CLR_TEXT_PRIMARY    = 0x00CCCCCC
CLR_TEXT_BRIGHT     = 0x00E0E0E0
CLR_TEXT_MUTED      = 0x00858585
CLR_TEXT_DISABLED   = 0x005A5A5A
CLR_BAR_FILL        = 0x007A7A7A

; Window / DWM / UxTheme constants
HWND_BROADCAST                    = 0xFFFF
SS_PATHELLIPSIS                   = 0x4000
DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19
DWMWA_USE_IMMERSIVE_DARK_MODE     = 20
DWMWA_BORDER_COLOR                = 34
DWMWA_CAPTION_COLOR               = 35
DWMWA_TEXT_COLOR                  = 36
MSGFLT_ALLOW                      = 1
ASFW_ANY                          = 0xFFFFFFFF

; Process access rights & NT info classes
PROCESS_SET_INFORMATION           = 0x0200
PROCESS_SET_QUOTA                 = 0x0100
PROCESS_SUSPEND_RESUME            = 0x0800
PROCESS_QUERY_LIMITED_INFORMATION = 0x1000
TH32CS_SNAPPROCESS                = 0x00000002
ProcessPowerThrottling            = 4
ProcessIoPriority                 = 33
POWER_THROTTLING_EXECUTION_SPEED  = 1
SystemMemoryListInformation       = 80
MemoryPurgeStandbyList            = 4
TokenElevation                    = 20
TOKEN_ADJUST_PRIVILEGES           = 0x0020
TOKEN_QUERY                       = 0x0008
SE_PRIVILEGE_ENABLED              = 0x0002

STATUS_ACCESS_DENIED              = 0xC0000022
STATUS_PRIVILEGE_NOT_HELD         = 0xC0000061
ERROR_INSUFFICIENT_BUFFER         = 122
ERROR_MORE_DATA                   = 234
ERROR_NO_MORE_ITEMS               = 259
ERROR_ALREADY_EXISTS              = 183
ERROR_ACCESS_DENIED               = 5

; Priority classes
IDLE_PRIORITY_CLASS               = 0x00000040
BELOW_NORMAL_PRIORITY_CLASS       = 0x00004000
NORMAL_PRIORITY_CLASS             = 0x00000020
ABOVE_NORMAL_PRIORITY_CLASS       = 0x00008000
HIGH_PRIORITY_CLASS               = 0x00000080
REALTIME_PRIORITY_CLASS           = 0x00000100

; Execution state & WinEventHook
ES_CONTINUOUS                     = 0x80000000
ES_SYSTEM_REQUIRED                = 0x00000001
EVENT_SYSTEM_FOREGROUND           = 0x0003
WINEVENT_OUTOFCONTEXT             = 0x0000
WINEVENT_SKIPOWNPROCESS           = 0x0002

; Power API
ACCESS_SCHEME                     = 16

; CPU topology
RelationProcessorCore             = 0
RelationAll                       = 0xFFFF

; Registry
HKEY_CURRENT_USER                 = 0x80000001
KEY_READ                          = 0x20019
KEY_SET_VALUE                     = 0x0002
REG_SZ                            = 1

; Shell NotifyIcon
NIM_ADD                           = 0
NIM_MODIFY                        = 1
NIM_DELETE                        = 2
NIF_MESSAGE                       = 1
NIF_ICON                          = 2
NIF_TIP                           = 4

; OpenFileName flags
OFN_FILEMUSTEXIST                 = 0x00001000
OFN_PATHMUSTEXIST                 = 0x00000800
OFN_HIDEREADONLY                  = 0x00000004

; Owner-draw / GDI constants
BS_OWNERDRAW                      = 0x0000000B
CBS_OWNERDRAWFIXED                = 0x00000010
CBS_HASSTRINGS                    = 0x00000200
ODT_COMBOBOX                      = 3
ODT_BUTTON                        = 4
ODS_SELECTED                      = 0x0001
ODS_DISABLED                      = 0x0004
ODS_FOCUS                         = 0x0010
DT_LEFT                           = 0
DT_CENTER                         = 1
DT_VCENTER                        = 4
DT_SINGLELINE                     = 0x20
DT_NOPREFIX                       = 0x800
DT_END_ELLIPSIS                   = 0x8000
TRANSPARENT                       = 1
PS_SOLID                          = 0
CB_GETLBTEXT                      = 0x0148
GWLP_WNDPROC                      = -4
WM_ERASEBKGND                     = 0x0014
WM_NCPAINT                        = 0x0085
WM_CTLCOLOREDIT                   = 0x0133
ODT_LISTBOX                       = 2
LBS_OWNERDRAWFIXED                = 0x0010
LB_SETITEMHEIGHT                  = 0x01A0
LB_SETITEMDATA                    = 0x019A
LB_GETITEMDATA                    = 0x0199
LBN_DBLCLK                        = 2
EN_CHANGE                         = 0x0300
EM_SETCUEBANNER                   = 0x1501
ES_AUTOHSCROLL                    = 0x0080

; Custom messages & timers
WM_APP                            = 0x8000
WM_TRAYICON                       = WM_APP + 1
ID_TIMER_REFRESH                  = 1
IDI_APP_ICON                      = 1
RT_MANIFEST                       = 24

; Main window control IDs
IDC_APP_LIST                      = 1001
IDC_BTN_ADD_PROC                  = 1002
IDC_BTN_ADD_FILE                  = 1003
IDC_BTN_REMOVE                    = 1004
IDC_LBL_DETAIL_HDR                = 1010
IDC_LBL_STATUS_VAL                = 1011
IDC_LBL_PID_VAL                   = 1012
IDC_LBL_MEM_VAL                   = 1013
IDC_LBL_PATH_VAL                  = 1014
IDC_CMB_PRIORITY                  = 1020
IDC_BTN_APPLY                     = 1021
IDC_BTN_CLEAN_APP                 = 1022
IDC_CMB_IO                        = 1023
IDC_CHK_ECO                       = 1024
IDC_LBL_AFFINITY_VAL              = 1025
IDC_BTN_AFFINITY                  = 1026
IDC_CMB_MAX_RAM                   = 1027
IDC_CHK_KEEP_AWAKE                = 1028
IDC_LBL_SYS_MEM                   = 1040
IDC_BTN_CLEAN_ALL                 = 1042
IDC_CHK_AUTO_TRIM                 = 1043
IDC_CMB_THRESHOLD                 = 1044
IDC_CMB_POWER                     = 1045
IDC_CHK_CPU_GUARD                 = 1046
IDC_CHK_CALM                      = 1047
IDC_LBL_MODE_HINT                 = 1048
IDC_CHK_STARTUP                   = 1049
IDC_BTN_ADMIN                     = 1050
IDC_LBL_STATUSBAR                 = 1060
IDC_LBL_SUMMARY                   = 1061
IDC_LBL_HDR_APPS                  = 1070
IDC_LBL_HDR_SYS                   = 1071
IDC_LBL_KEY_1                     = 1080
IDC_LBL_KEY_2                     = 1081
IDC_LBL_KEY_3                     = 1082
IDC_LBL_KEY_4                     = 1083
IDC_LBL_KEY_5                     = 1084
IDC_LBL_KEY_6                     = 1085
IDC_LBL_KEY_7                     = 1086
IDC_LBL_KEY_8                     = 1087
IDC_LBL_KEY_9                     = 1088
IDC_LBL_HINT_1                    = 1090
IDC_LBL_HINT_2                    = 1091

; Tray & list context menu IDs
IDM_TRAY_OPEN                     = 2001
IDM_TRAY_CLEAN_ALL                = 2002
IDM_TRAY_CALM                     = 2003
IDM_TRAY_PAUSE                    = 2004
IDM_TRAY_EXIT                     = 2005

IDM_LIST_CLEAN                    = 2101
IDM_LIST_SUSPEND                  = 2102
IDM_LIST_RESUME                   = 2103
IDM_LIST_REMOVE                   = 2104

; Picker dialog control IDs
IDC_PICK_LIST                     = 3001
IDC_PICK_ADD                      = 3002
IDC_PICK_CANCEL                   = 3003
IDC_PICK_FILTER                   = 3004

; Affinity dialog control IDs
IDC_AFF_OK                        = 4001
IDC_AFF_CANCEL                    = 4002
IDC_AFF_ALL                       = 4003
IDC_AFF_PHYS                      = 4004
IDC_AFF_P                         = 4005
IDC_AFF_E                         = 4006
IDC_AFF_LIST                      = 4010

; Tracked app limits
MAX_APPS                          = 64
MAX_POWER_PLANS                   = 16
MAX_CORES                         = 64
MAX_PICK_PROCS                    = 1024
MAX_GUARD_PROCS                   = 1024
AUTO_TRIM_COOLDOWN_MS             = 120000

; Structs
struct MEMORYSTATUSEX
  dwLength                dd ?
  dwMemoryLoad            dd ?
  ullTotalPhys            dq ?
  ullAvailPhys            dq ?
  ullTotalPageFile        dq ?
  ullAvailPageFile        dq ?
  ullTotalVirtual         dq ?
  ullAvailVirtual         dq ?
  ullAvailExtendedVirtual dq ?
ends

struct PROCESS_MEMORY_COUNTERS_EX2
  cb                        dd ?
  PageFaultCount            dd ?
  PeakWorkingSetSize        dq ?
  WorkingSetSize            dq ?
  QuotaPeakPagedPoolUsage   dq ?
  QuotaPagedPoolUsage       dq ?
  QuotaPeakNonPagedPoolUsage dq ?
  QuotaNonPagedPoolUsage    dq ?
  PagefileUsage             dq ?
  PeakPagefileUsage         dq ?
  PrivateUsage              dq ?
  PrivateWorkingSetSize     dq ?
  SharedCommitUsage         dq ?
ends

struct PROCESS_POWER_THROTTLING_STATE
  Version     dd ?
  ControlMask dd ?
  StateMask   dd ?
ends

struct LUID
  LowPart  dd ?
  HighPart dd ?
ends

struct TOKEN_PRIVILEGES
  PrivilegeCount dd ?
  Luid           LUID
  Attributes     dd ?
ends

struct PROCESSENTRY32W
  dwSize              dd ?
  cntUsage            dd ?
  th32ProcessID       dd ?
  _pad0               dd ?
  th32DefaultHeapID   dq ?
  th32ModuleID        dd ?
  cntThreads          dd ?
  th32ParentProcessID dd ?
  pcPriClassBase      dd ?
  dwFlags             dd ?
  szExeFile           rw 260
  _pad1               dd ?
ends

struct NOTIFYICONDATAW_MIN
  cbSize           dd ?
  _pad0            dd ?
  hWnd             dq ?
  uID              dd ?
  uFlags           dd ?
  uCallbackMessage dd ?
  _pad1            dd ?
  hIcon            dq ?
  szTip            rw 64
ends

struct TRACKED_APP
  Name           rw 64
  Path           rw 260
  Priority       dd ?     ; 0=Idle,1=Below,2=Normal,3=Above,4=High
  IoPriority     dd ?     ; 0=VeryLow,1=Low,2=Normal,3=High
  EfficiencyMode dd ?     ; 0/1
  PreventSleep   dd ?     ; 0/1
  AutoTrimMb     dd ?     ; 0,256,512,1024,2048,4096,8192
  _pad0          dd ?
  AffinityMask   dq ?     ; 0 = All
  ; Runtime fields
  IsRunning      dd ?
  FirstPid       dd ?
  PidCount       dd ?
  AccessDenied   dd ?
  WorkingSet     dq ?
  LastTrimTick   dq ?
ends

struct POWER_PLAN_ITEM
  Id   rb 16
  Name rw 128
ends

struct PICK_ITEM
  Pid   dd ?
  Count dd ?
  Name  rw 64
  Path  rw 260
ends

struct GUARD_ENTRY
  Pid        dd ?
  SeenGen    dd ?
  StartTime  dq ?     ; process creation FILETIME (guards against PID reuse)
  PrevCpu    dq ?
  HighTicks  dd ?
  LowTicks   dd ?
  Restrained dd ?
  OrigPrio   dd ?
ends
