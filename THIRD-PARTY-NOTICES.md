# Third-party notices

Where Is My Money is licensed under the [MIT License](LICENSE). It uses the software and the font below. Each of them keeps its own licence
and copyright, which are named here and whose texts follow. This file is not legal advice.

## Shipped with the application

| Package | Licence | Copyright |
|---|---|---|
| Avalonia, Avalonia.Desktop, Avalonia.Android, Avalonia.Themes.Fluent (and the other Avalonia.* packages they bring: Avalonia.Skia, Avalonia.HarfBuzz, Avalonia.Native, Avalonia.Win32, Avalonia.X11, Avalonia.FreeDesktop, Avalonia.Remote.Protocol, Avalonia.BuildServices, Avalonia.Angle.Windows.Natives) | MIT | Copyright 2013-2026 © The AvaloniaUI Project |
| MicroCom.Runtime (of Avalonia) | MIT | Copyright 2021 © Nikita Tsukanov |
| Tmds.DBus.Protocol (of Avalonia) | MIT | Tom Deseyn |
| CommunityToolkit.Mvvm | MIT | (c) .NET Foundation and Contributors. All rights reserved. |
| Xamarin.AndroidX.* (with Xamarin.AndroidX.Core.SplashScreen), Xamarin.Kotlin.StdLib, Xamarin.KotlinX.*, Xamarin.Google.Guava.ListenableFuture, Xamarin.JSpecify, Xamarin.Jetbrains.Annotations: only in the Android app, the .NET bindings of the Android libraries | MIT (the bindings) and Apache-2.0 (the libraries they wrap: AndroidX, Kotlin and kotlinx.coroutines, Guava ListenableFuture, JSpecify, JetBrains Annotations) | © Microsoft Corporation. All rights reserved. (the bindings); the libraries belong to The Android Open Source Project, JetBrains s.r.o., Google and The JSpecify Authors |
| LiveChartsCore.SkiaSharpView.Avalonia (with LiveChartsCore and LiveChartsCore.SkiaSharpView) | MIT | Copyright (c) 2021 Alberto Rodriguez Orozco |
| Microsoft.EntityFrameworkCore.Sqlite (with Microsoft.EntityFrameworkCore, its Relational, Abstractions and Sqlite.Core parts, and Microsoft.Data.Sqlite.Core) | MIT | © Microsoft Corporation. All rights reserved. |
| Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.DependencyInjection.Abstractions (with the other Microsoft.Extensions.* packages and Microsoft.IO.RecyclableMemoryStream that Entity Framework brings) | MIT | © Microsoft Corporation. All rights reserved. |
| SkiaSharp, SkiaSharp.HarfBuzz, HarfBuzzSharp (with their native assets) | MIT | Copyright (c) 2015-2016 Xamarin, Inc.; Copyright (c) 2017-2018 Microsoft Corporation |
| Skia (inside the native assets of SkiaSharp) | BSD-3-Clause | Copyright (c) 2011 Google Inc. |
| HarfBuzz (inside the native assets of HarfBuzzSharp) | "Old MIT" | Copyright © 2010-2022 Google, Inc. and the other authors named in <https://github.com/harfbuzz/harfbuzz/blob/main/COPYING> |
| SQLitePCLRaw (bundle_e_sqlite3, core, lib.e_sqlite3 with its Android build lib.e_sqlite3.android, provider.e_sqlite3) | Apache-2.0 | Copyright 2014-2024 SourceGear, LLC |
| SQLite (inside lib.e_sqlite3) | public domain | The authors of SQLite dedicated it to the public domain: <https://www.sqlite.org/copyright.html> |
| Manrope (the font in `src/WhereIsMyMoney.Desktop/Assets/Fonts`) | SIL Open Font License 1.1 | Copyright 2018 The Manrope Project Authors (<https://github.com/sharanda/manrope>); the licence text is in [OFL.txt](src/WhereIsMyMoney.Desktop/Assets/Fonts/OFL.txt) |

## Used to build only (not part of the application)

| Package | Licence | Where |
|---|---|---|
| MinVer | Apache-2.0 | It works out the version of the application from the git tags at build time. |
| Microsoft.EntityFrameworkCore.Design | MIT | It is used for the migrations at development time. |

The tests use further packages (xUnit, Avalonia.Headless, Microsoft.Data.Sqlite, Microsoft.NET.Test.Sdk, coverlet); none of them is shipped.

## Licence texts

### MIT

Every package marked MIT above is under the MIT licence with the copyright line given in its row:

```
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### BSD-3-Clause (Skia)

```
Copyright (c) 2011 Google Inc. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

  * Redistributions of source code must retain the above copyright
    notice, this list of conditions and the following disclaimer.

  * Redistributions in binary form must reproduce the above copyright
    notice, this list of conditions and the following disclaimer in
    the documentation and/or other materials provided with the
    distribution.

  * Neither the name of the copyright holder nor the names of its
    contributors may be used to endorse or promote products derived
    from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### Apache-2.0 (SQLitePCLRaw, MinVer, the Android libraries)

The text of the Apache License, Version 2.0 is at <https://www.apache.org/licenses/LICENSE-2.0>.

### HarfBuzz

The text of the licence of HarfBuzz is in <https://github.com/harfbuzz/harfbuzz/blob/main/COPYING>.

### SIL Open Font License 1.1 (Manrope)

The text is in [OFL.txt](src/WhereIsMyMoney.Desktop/Assets/Fonts/OFL.txt) (the file is also embedded in the application together with the font).
