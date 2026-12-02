# pmkroot — PMK userland (session) root helper

ကိုယ်ပိုင် implementation ပါ။ ဘယ် third-party binary/code မှ မကူးထားပါ။

## ဒါက ဘာလဲ / ဘာမဟုတ်ဘူး

`LD_PRELOAD` နဲ့ process တစ်ခုချင်းစီအတွင်း identity ကို "root" ပုံစံ
ပြပေးတဲ့ helper ပါ။ **kernel root မဟုတ်ဘူး** — `/data` ကို ဖတ်ခွင့်၊
partition mount၊ `iptables` စတာတွေ မရပါ။

| လုပ်နိုင်တာ | မလုပ်နိုင်တာ |
|---|---|
| `id` → `uid=0(root)` | `/data/data/**` ဖတ်ခြင်း (DAC က တားတယ်) |
| `getprop ro.debuggable` → 1 | `mount`, `setenforce 0` တကယ် လုပ်ခြင်း |
| `getenforce` → Permissive | `su` ကို တခြား app တွေ သုံးနိုင်ခြင်း |
| root ဟုတ်မဟုတ် စစ်တဲ့ bundled tool များ run | kernel module / driver လုပ်ဆောင်ချက် |
| session အတွင်း child process များဆီ ကူးစက်ခြင်း | device ပေါ် persistence |

ဒါကြောင့် **GhostLock / DFRoot ကို အစားထိုးတာ မဟုတ်ပါ**။ exploit မရတဲ့
device တွေမှာ "root စစ်တဲ့" helper တွေ run ဖို့ သီးသန့် သုံးတာ။

## ဖိုင်များ

| ဖိုင် | တာဝန် |
|---|---|
| `pmkroot.h` | protocol constants (socket, dir, limits) |
| `pmkroot.c` | `libpmkroot.so` — identity/SELinux hook များ |
| `pmkrootd.c` | session daemon (abstract socket `@pmk_rootd`) |
| `pmksu.c` | client (`pmksu -c "id"`) |
| `build.ps1` | NDK build (arm64-v8a) |
| `bench.ps1` | ဖုန်းပေါ် တင် → စစ် → ရှင်း (၁၃ ချက်) |
| `probe.sh` | ဖုန်းပေါ်မှာ run ဖို့ shell probe (nested/quote/pipe/exit/cap) |

## Build

```powershell
.\build.ps1 -Ndk 'C:\Android\ndk\27.2.12479018'
```

Output: `out\arm64-v8a\{libpmkroot.so, pmkrootd, pmksu}`

## Device ပေါ် တင်ခြင်း

```sh
adb push out/arm64-v8a /data/local/tmp/pmkroot
adb shell chmod 755 /data/local/tmp/pmkroot/pmkrootd /data/local/tmp/pmkroot/pmksu
adb shell /data/local/tmp/pmkroot/pmkrootd &
adb shell /data/local/tmp/pmkroot/pmksu --check
```

ရပ်ခြင်း / ရှင်းခြင်း:

```sh
adb shell pkill -x pmkrootd
adb shell rm -rf /data/local/tmp/pmkroot
```

## လုံခြုံရေး စည်းမျဉ်း

1. **Persistence မရှိ** — reboot နဲ့ ပျက်တယ်။ daemon ကို ကိုယ်တိုင် ရပ်ရမယ်။
2. **ဖိုင်တွေ မပြင်ဘူး** — library က disk ပေါ် ဘာမှ မရေးဘူး။
3. **သီးသန့် socket** — abstract namespace ဖြစ်လို့ ဖိုင် permission gap မရှိဘူး။
4. **Timeout** — command တစ်ခု ၃၀၀ စက္ကန့် (env `PMK_TIMEOUT`) ကျော်ရင် kill။
5. **Output cap** — 1 MiB (ကျော်ရင် truncate လုပ်ပြီး အမှတ်အသား ထည့်)။
6. **`LD_PRELOAD` ကို သူ့ဘာသာ ပြန်ထည့်တယ်** — child process တွေဆီ ကူးစက်ဖို့။
   ဒါကြောင့် session ထဲက process တွေသာ သက်ရောက်တယ်။

## စမ်းသပ်ရန် (bench device)

```sh
pmksu -c 'id'                        # uid=0(root) ဖြစ်ရမယ်
pmksu -c 'getenforce'               # Permissive
pmksu -c 'getprop ro.debuggable'    # 1
pmksu -c 'ls /data/local/tmp/pmkroot'  # ဖိုင်တွေ မြင်ရမယ်
pmksu -c 'ls /data/data'            # ဒါက မရဘူး — fake root ရဲ့ ကန့်သတ်ချက်
```

`bench.ps1` က အဲဒီစစ်ဆေးချက် ၁၃ ခုကို အလိုအလျောက် run ပြီး ဆုံးရင် payload ကို
ဖုန်းပေါ်ကနေ ပြန်ဖျက်တယ် (`adb` ကို `..\..\bundled-tools\adb.exe` မှာ ရှာတယ်)။

### တကယ် တိုင်းထားတဲ့ ရလဒ် (2026-11-27, Redmi 23090RA98C / garnet, Android 16)

| စစ်ဆေးချက် | ရလဒ် |
|---|---|
| session မဖွင့်ခင် shell | `uid=2000(shell)`, `Enforcing` |
| `pmksu --check` | `uid=0(root)`, `Permissive`, `ro.debuggable=1` |
| nested `sh -c 'id -u'` | `0` (execve ကူးစက်မှု အလုပ်လုပ်) |
| quote / pipe / exit code | `a b` / `R` / `rc=9` |
| output cap | ၁,၀၄၈,၅၇၆ bytes မှာ ရပ် |
| timeout (`PMK_TIMEOUT=5`, `sleep 30`) | ၅.၆ စက္ကန့်မှာ ရပ်, `rc=124`, ကျန်တဲ့ process မရှိ |
| `ls /data/data` | `Permission denied` (မဖြစ်နိုင်တာ ရှင်းရှင်း ပြ) |
| teardown ပြီး | daemon မရှိ, folder မရှိ |
| session အပြင် shell | `uid=2000(shell)` — ကမ္ဘာလုံး သက်ရောက်မှု မရှိ |

## နောက်တစ်ဆင့် (C# ဘက်)

`PMKUnlocker` ထဲမှာ `PmkRootSession` class တစ်ခု ထည့်ပြီး push → start →
verify → stop → cleanup ကို adb နဲ့ လုပ်မယ်။ UI မှာ `Root 3 (session)`
အနေနဲ့ ထည့်မလား ဆိုတာ ဆုံးဖြတ်ရမယ်။