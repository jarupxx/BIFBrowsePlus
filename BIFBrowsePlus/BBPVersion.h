// BBPVersion.h
// BIFBrowsePlus のバージョン情報の共通定義。bbpcli.rc / BIFInject.rc / BrowseHook.rc から取り込む。
// バージョンを上げるときはここだけを書き換える(ほかの数値は C# 側の csproj と合わせる)。
// 注意: rc.exe からも読まれるので、ここには #define だけを書く(C/C++ の宣言は置かない)。
#ifndef BBP_VERSION_H
#define BBP_VERSION_H

#define BBP_VER_NUM     0,2,1,1
#define BBP_VER_STR     "0.2.1.1.0\0"
#define BBP_PRODUCT_STR "BIFBrowsePlus\0"
#define BBP_COPYRIGHT   "Copyright (C) 2026 jarupxx. All rights reserved.\0"

#endif
