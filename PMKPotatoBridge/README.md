PMKPotatoBridge
================

GPL-3.0-or-later helper that performs the Huawei/Honor Kirin bootloader unlock for PMK Mobile Tool.

Why it exists
-------------
Potato.ImageFlasher.dll and Potato.Fastboot.dll come from PotatoNV, which is GPL-3.0. As long as
PMKUnlocker.exe linked them directly, the closed-source program was a GPL combined work. This
program is now the only thing that links them. It is GPL-3.0 itself, its source ships with the
product (licenses\sources\PMKPotatoBridge), and PMKUnlocker runs it as a separate process.

The unlock sequence is the PotatoNV flow: upload the model's bootloader images into RAM over the
HUAWEI COM port, wait for fastboot, confirm FBLOCK is unlocked, write FBLOCK/WVLOCK/USRKEY through
'getvar:nve:<prop>@', reboot, and return the new unlock code.

Build
-----

    dotnet build -c Release PMKPotatoBridge.csproj

x86 is required: the PotatoNV libraries and libusb-1.0.dll in the program folder are 32-bit.
At run time the program expects Potato.Fastboot.dll, Potato.ImageFlasher.dll,
LibUsbDotNet.LibUsbDotNet.dll and libusb-1.0.dll beside its exe (they ship there).

Usage
-----

    PMKPotatoBridge.exe unlock <request.json>

Request (written by PMKUnlocker, one file per run, deleted afterwards):

    {
      "Port": "COM3",
      "Model": "kirin970",
      "Images": [ { "Role": "fastboot", "Path": "C:\\bl\\fastboot.img",
                    "Address": 4096, "Hash": "sha1 of the image, may be empty" } ]
    }

Output: one record per line, flushed as it is produced, so the caller can stream it into its log:

    LOG|<colour>|<text>        colour: white, gray, cyan, green, orange, red, orangered
    PROG|<0-100>|<caption>
    RESULT|{"Ok":true,"Code":"ABCD...","Error":""}

The caller kills the process to cancel; the bridge holds no state on disk.

Exit codes: 0 = RESULT Ok, 2 = unlock failed, 64 = usage error.

Licence
-------

This program is free software: you can redistribute it and/or modify it under the terms of the GNU
General Public License as published by the Free Software Foundation, either version 3 of the License,
or (at your option) any later version. It is distributed in the hope that it will be useful, but
WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
PARTICULAR PURPOSE. See licenses\GPL-3.0.txt, or <https://www.gnu.org/licenses/gpl-3.0.txt>.

Copyright (C) 2026 PMK.
