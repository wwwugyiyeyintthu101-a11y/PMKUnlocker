Source code shipped for GPL compliance
======================================

  PMKPotatoBridge\  Complete source of PMKPotatoBridge.exe (GPL-3.0-or-later): the GPL program that
                    links PotatoNV and performs the Kirin unlock. It builds with:

                        dotnet build -c Release ..\..\..\PMKPotatoBridge\PMKPotatoBridge.csproj

                    from a checkout of the source repository (the project file is in the same
                    folder). Potato.Fastboot.dll, Potato.ImageFlasher.dll and
                    LibUsbDotNet.LibUsbDotNet.dll must be beside the executable at run time; they
                    are the copies shipped in the program folder.

  mtkclient\ ...... Revision, patches and rebuild instructions for mtk.exe. The complete source is
                    available under the written offer in SOURCE-OFFER.txt.

Every other GPL/LGPL component is an unmodified upstream build; SOURCE-OFFER.txt lists the exact
repository for each.
