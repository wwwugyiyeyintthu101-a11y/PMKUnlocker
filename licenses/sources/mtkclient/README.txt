mtk.exe - corresponding source
==============================

mtk.exe is a PyInstaller build of bkerler/mtkclient at revision ebe450da (2026-08-16), GPL-3.0,
with the patches below. mtkclient-lock.json in the source repository carries the same record plus
the SHA-256 of every shipped file.

Rebuild
-------

    git clone https://github.com/bkerler/mtkclient
    git checkout ebe450da
    # apply the changes below
    python -m PyInstaller --onefile mtk.py --name mtk

Patches (2026-11-14 rebuild)
----------------------------

1. mtkclient/Library/xflash_lib.py, send_param(): the USB write chunk size was 0x200; changed to
   0x10000. With 512-byte writes the tool capped at roughly 7 MB/s on real hardware.

2. Packet-length logging: the per-packet length line in the USB transport is printed only for the
   first call instead of for every transfer (it flooded the log and slowed large writes).

3. Command parser: 'multi' and 'script' arguments are split with shlex so quoted paths containing
   spaces work.

4. Reset path (cmd 'reset'): instead of a BOOT_TO stub, the device's own preloader (dumped from RAM
   at BROM connect and EMI-validated) is booted at 0x200000, which enters the normal cold-boot
   chain; DA shutdown and the stub remain as fallbacks. This is what makes 'Reset Device' reboot
   into Android on MT6765/eMMC hardware.

The earlier 2.2.9 build additionally had a 'wfscatter' verb and wrapped preloader writes in the
EMMC_BOOT+BRLYT format. Those are not in the 2026-11-14 binary; the C# ScatterWriter does that
wrapping now.

Corresponding source
--------------------
PMK offers the complete patched source tree of the exact shipped binary under the written offer in
licenses\SOURCE-OFFER.txt (valid three years). Keep the build tree and these patch notes archived.

