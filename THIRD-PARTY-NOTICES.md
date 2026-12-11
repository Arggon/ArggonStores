# Third-party notices

This file lists the third-party .NET packages that the ArggonStores container images (api, web and db-scripts) carry, grouped by license, the base images and programs they are built on, the frontend assets bundled with the web image, and the third-party notices of the WebAssembly runtime pack that the web image ships.

Package names are listed without version numbers on purpose: Dependabot version bumps keep this file valid, and only structural dependency changes require regenerating it with `python3 scripts/oss/third-party-notices.py`. CI verifies the committed copy with the same script in `--check` mode.

ArggonStores itself is licensed under GNU AGPL-3.0 or, alternatively, under the ArggonStores Commercial License; see `LICENSE`, `COMMERCIAL-LICENSE.md` and `NOTICE`.

The following packages are deliberately not listed: none of their content is published into the images. Each one is declared with its reason in `scripts/oss/third-party-notices.py`, which fails when a restored package no longer matches its declaration. A development dependency is left out together with everything that only it brings in; the dependencies of the other excluded packages are still checked and listed when they ship.

- **Microsoft.AspNetCore.Components.Analyzers** — Roslyn analyzers: they run in the compiler and contribute no file to the published output
- **Microsoft.AspNetCore.Components.WebAssembly.DevServer** — development server used by dotnet run; its tools are not published
- **Microsoft.DotNet.HotReload.WebAssembly.Browser** — browser hot-reload shim that only Debug builds reference: the 10.0.1xx SDK band adds it as an implicit package, later bands carry it inside the SDK, and a Release publish copies none of it
- **Microsoft.EntityFrameworkCore.Analyzers** — Roslyn analyzers: they run in the compiler and contribute no file to the published output
- **Microsoft.EntityFrameworkCore.Design** — design-time components for the Entity Framework Core tools; the nuspec marks it as a development dependency, so it and everything below it are design-time only
- **Microsoft.Extensions.ApiDescription.Server** — MSBuild tasks for build-time OpenAPI document generation; the nuspec marks it as a development dependency, so it and everything below it are design-time only
- **Microsoft.NET.ILLink.Tasks** — MSBuild tasks that run the IL linker on the build machine
- **Microsoft.NET.Sdk.WebAssembly.Pack** — build targets of the Blazor WebAssembly SDK; the only file it adds to a publish is web.config at the publish root, which the web image does not copy
- **Swashbuckle.AspNetCore** — meta package without assemblies; its components Swashbuckle.AspNetCore.Swagger, Swashbuckle.AspNetCore.SwaggerGen and Swashbuckle.AspNetCore.SwaggerUI are listed individually

## MIT

MIT License

Copyright (c) [year] [copyright holders]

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

Packages under this license:

- **Aspire.Npgsql.EntityFrameworkCore.PostgreSQL** — © Microsoft Corporation. All rights reserved.
- **BCrypt.Net-Next** — 2006-2021 Chris McKee, Ryan D. Emerl, Damien Miller
- **ErrorOr** — license resolved from the repository: https://github.com/error-or/error-or/blob/main/LICENSE.md (the nuspec declares no license node; the repository LICENSE file is MIT)
- **mercadopago-sdk** — license resolved from the repository: https://github.com/mercadopago/dx-dotnet/blob/master/LICENSE (the nuspec only carries a licenseUrl; the repository LICENSE file is MIT)
- **Microsoft.AspNetCore.App.Internal.Assets** — © Microsoft Corporation. All rights reserved. (ships blazor.webassembly.js into wwwroot/_framework of the web image)
- **Microsoft.AspNetCore.Authentication.JwtBearer** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.Authorization** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.Components** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.Components.Forms** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.Components.Web** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.Components.WebAssembly** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.Connections.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.Cryptography.Internal** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.DataProtection** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.DataProtection.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.Http.Connections.Client** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.Http.Connections.Common** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.Metadata** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.OpenApi** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.SignalR.Client** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.SignalR.Client.Core** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.SignalR.Common** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.SignalR.Protocols.Json** — © Microsoft Corporation. All rights reserved.
- **Microsoft.AspNetCore.WebUtilities** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Bcl.Cryptography** — © Microsoft Corporation. All rights reserved.
- **Microsoft.EntityFrameworkCore** — © Microsoft Corporation. All rights reserved.
- **Microsoft.EntityFrameworkCore.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.EntityFrameworkCore.Relational** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Caching.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Caching.Memory** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Configuration** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Configuration.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Configuration.Binder** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Configuration.CommandLine** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Configuration.EnvironmentVariables** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Configuration.FileExtensions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Configuration.Json** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Configuration.UserSecrets** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.DependencyInjection** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.DependencyInjection.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Diagnostics** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Diagnostics.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Diagnostics.HealthChecks** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Features** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.FileProviders.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.FileProviders.Physical** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.FileSystemGlobbing** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Hosting** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Hosting.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Http** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Logging** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Logging.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Logging.Configuration** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Logging.Console** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Logging.Debug** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Logging.EventLog** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Logging.EventSource** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Options** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Options.ConfigurationExtensions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Primitives** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.ServiceDiscovery** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.ServiceDiscovery.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Extensions.Validation** — © Microsoft Corporation. All rights reserved.
- **Microsoft.IdentityModel.Abstractions** — © Microsoft Corporation. All rights reserved.
- **Microsoft.IdentityModel.JsonWebTokens** — © Microsoft Corporation. All rights reserved.
- **Microsoft.IdentityModel.Logging** — © Microsoft Corporation. All rights reserved.
- **Microsoft.IdentityModel.Protocols** — © Microsoft Corporation. All rights reserved.
- **Microsoft.IdentityModel.Protocols.OpenIdConnect** — © Microsoft Corporation. All rights reserved.
- **Microsoft.IdentityModel.Tokens** — © Microsoft Corporation. All rights reserved.
- **Microsoft.JSInterop** — © Microsoft Corporation. All rights reserved.
- **Microsoft.JSInterop.WebAssembly** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Net.Http.Headers** — © Microsoft Corporation. All rights reserved.
- **Microsoft.OpenApi** — © Microsoft Corporation. All rights reserved.
- **Microsoft.Win32.SystemEvents** — © Microsoft Corporation. All rights reserved.
- **Newtonsoft.Json** — Copyright © James Newton-King 2008
- **QRCoder** — Copyright © 2013-2025 Raffael Herrmann. Copyright © 2024-2025 Shane Krueger. All rights reserved.
- **Swashbuckle.AspNetCore.Swagger** — Copyright (c) 2016-2026 Richard Morris
- **Swashbuckle.AspNetCore.SwaggerGen** — Copyright (c) 2016-2026 Richard Morris
- **Swashbuckle.AspNetCore.SwaggerUI** — Copyright (c) 2016-2026 Richard Morris
- **System.Configuration.ConfigurationManager** — © Microsoft Corporation. All rights reserved.
- **System.Diagnostics.EventLog** — © Microsoft Corporation. All rights reserved.
- **System.Drawing.Common** — © Microsoft Corporation. All rights reserved.
- **System.IdentityModel.Tokens.Jwt** — © Microsoft Corporation. All rights reserved.
- **System.Security.Cryptography.Pkcs** — © Microsoft Corporation. All rights reserved.
- **System.Security.Cryptography.ProtectedData** — © Microsoft Corporation. All rights reserved.
- **System.Security.Cryptography.Xml** — © Microsoft Corporation. All rights reserved.
- **System.Security.Permissions** — © Microsoft Corporation. All rights reserved.
- **System.Windows.Extensions** — © Microsoft Corporation. All rights reserved.
- **TimeZoneConverter**

## Apache-2.0

                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.

Packages under this license:

- **AspNetCore.HealthChecks.NpgSql**
- **OpenTelemetry** — Copyright The OpenTelemetry Authors
- **OpenTelemetry.Api** — Copyright The OpenTelemetry Authors
- **OpenTelemetry.Api.ProviderBuilderExtensions** — Copyright The OpenTelemetry Authors
- **OpenTelemetry.Exporter.OpenTelemetryProtocol** — Copyright The OpenTelemetry Authors
- **OpenTelemetry.Extensions.Hosting** — Copyright The OpenTelemetry Authors
- **OpenTelemetry.Instrumentation.AspNetCore** — Copyright The OpenTelemetry Authors
- **OpenTelemetry.Instrumentation.EntityFrameworkCore** — Copyright The OpenTelemetry Authors
- **OpenTelemetry.Instrumentation.Http** — Copyright The OpenTelemetry Authors

## PostgreSQL

PostgreSQL Database Management System
(formerly known as Postgres, then as Postgres95)

Portions Copyright (c) 1996-2025, The PostgreSQL Global Development Group

Portions Copyright (c) 1994, The Regents of the University of California

Permission to use, copy, modify, and distribute this software and its
documentation for any purpose, without fee, and without a written agreement
is hereby granted, provided that the above copyright notice and this
paragraph and the following two paragraphs appear in all copies.

IN NO EVENT SHALL THE UNIVERSITY OF CALIFORNIA BE LIABLE TO ANY PARTY FOR
DIRECT, INDIRECT, SPECIAL, INCIDENTAL, OR CONSEQUENTIAL DAMAGES, INCLUDING
LOST PROFITS, ARISING OUT OF THE USE OF THIS SOFTWARE AND ITS DOCUMENTATION,
EVEN IF THE UNIVERSITY OF CALIFORNIA HAS BEEN ADVISED OF THE POSSIBILITY OF
SUCH DAMAGE.

THE UNIVERSITY OF CALIFORNIA SPECIFICALLY DISCLAIMS ANY WARRANTIES,
INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND
FITNESS FOR A PARTICULAR PURPOSE. THE SOFTWARE PROVIDED HEREUNDER IS ON AN
"AS IS" BASIS, AND THE UNIVERSITY OF CALIFORNIA HAS NO OBLIGATIONS TO PROVIDE
MAINTENANCE, SUPPORT, UPDATES, ENHANCEMENTS, OR MODIFICATIONS.

Packages under this license:

- **Npgsql** — Copyright 2025 © The Npgsql Development Team
- **Npgsql.DependencyInjection** — Copyright 2025 © The Npgsql Development Team
- **Npgsql.EntityFrameworkCore.PostgreSQL** — Copyright 2025 © The Npgsql Development Team
- **Npgsql.OpenTelemetry** — Copyright 2025 © The Npgsql Development Team

## Base images and bundled programs

The published images are built on top of, and ship together with, the following components; each keeps its own license. The build stages of the Dockerfiles are declared in the generator but nothing from them ships.

| Component | License | Ships in | Source |
| --- | --- | --- | --- |
| BusyBox (busybox:musl) | GPL-2.0-only | the api image, as the /usr/bin/busybox healthcheck binary | https://www.busybox.net/license.html |
| .NET runtime and ASP.NET Core (mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra) | MIT | the api and db-scripts images | https://github.com/dotnet/aspnetcore/blob/main/LICENSE.txt and https://github.com/dotnet/runtime/blob/main/LICENSE.TXT |
| nginx (nginx:1.31-alpine) | BSD-2-Clause | the web image | https://nginx.org/LICENSE and https://github.com/nginx/nginx/blob/master/LICENSE |
| PostgreSQL (postgres:16-bookworm) | PostgreSQL License | the backup image | https://www.postgresql.org/about/licence/ |
| age | BSD-3-Clause | the backup image (installed with apt-get) | https://github.com/FiloSottile/age/blob/main/LICENSE |
| rclone | MIT | the backup image (installed with apt-get) | https://github.com/rclone/rclone/blob/master/COPYING |
| Blazor WebAssembly runtime: the .NET runtime and base class libraries compiled to WebAssembly (dotnet.native.wasm), the JavaScript glue (dotnet.js, dotnet.runtime.js) and the ICU data, published under wwwroot/_framework by the Microsoft.NETCore.App.Runtime.Mono.browser-wasm runtime pack | MIT | the web image | https://github.com/dotnet/runtime/blob/main/LICENSE.TXT |

BusyBox is a separate, unmodified program inside the api image (mere aggregation): its GPL-2.0-only license covers BusyBox itself and does not extend to ArggonStores.

The .NET runtime pack bundles third-party components of its own. Their notices are not reproduced here: each image that ships the pack carries an exact copy of its `THIRD-PARTY-NOTICES.TXT`, outside the web root, taken from the pack that the Docker build restores. CI checks the SHA-256 of each copy against the file of the pack restored by the same SDK. The SDK bands in use restore different runtime versions of the pack, so the copy lists the notices of the runtime version its image was built with.

- the web image: `/usr/share/arggonstores/THIRD-PARTY-NOTICES.runtime-pack.txt`

The generator pins every notice of the pack in `scripts/oss/runtime-pack-notices.json` and fails when a notice appears, disappears or changes its text. The notices of the pack, with the license identifier read from each, are:

| Notice | License |
| --- | --- |
| "Faster Unsigned Division by Constants" | LicenseRef-Public-Domain |
| Algorithm from RFC 4122 - A Universally Unique IDentifier (UUID) URN Namespace | LicenseRef-RFC-4122-UUID |
| amd/aocl-libm-ose | BSD-3-Clause |
| Apple header files | BSD-4-Clause |
| ASP.NET | Apache-2.0 |
| Avx512Vbmi base64 encoding / decoding | BSD-2-Clause |
| Berkeley SoftFloat Release 3e | BSD-3-Clause |
| Bit Twiddling Hacks | LicenseRef-Public-Domain |
| Bob Jenkins | LicenseRef-Bob-Jenkins |
| Brotli | MIT, BSD-3-Clause |
| C# Implementation of Fast CRC Computation | Apache-2.0 |
| code from The Practice of Programming | LicenseRef-Lucent |
| DirectX Math Library | MIT |
| Euclidean Affine Functions and Applications to Calendar Algorithms | NONE |
| Fast CRC Computation | BSD-3-Clause |
| FastFloat algorithm | MIT |
| fastmod (https://github.com/lemire/fastmod), ibm-fpgen (https://github.com/nigeltao/parse-number-fxx-test-data) and fastrange (https://github.com/lemire/fastrange) | Apache-2.0 |
| fmtlib/fmt | MIT |
| FormatJS Intl.Segmenter grapheme segmentation algorithm | MIT |
| Greg Parker | LicenseRef-Public-Domain |
| ICU | Unicode-DFS-2016, X-ICU, LicenseRef-Public-Domain, BSD-3-Clause |
| Intel | BSD-2-Clause |
| International Organization for Standardization | LicenseRef-ISO-8879 |
| JavaScript queues | CC0-1.0 |
| Jb Evain | MIT |
| Json.NET | MIT |
| ldap4net | MIT |
| libunwind based code | MIT |
| LinuxTracepoints | MIT |
| lz4net | BSD-2-Clause |
| m-ou-se/floatconv | BSD-2-Clause |
| MessagePack-CSharp | MIT |
| mimalloc | MIT |
| Mono | MIT |
| MsQuic | MIT |
| MurmurHash3 | LicenseRef-Public-Domain |
| musl | MIT |
| National Institute of Standards and Technology ACVP Data | LicenseRef-NIST |
| Nerdbank.Streams | MIT |
| opentelemetry-dotnet | Apache-2.0 |
| Printing Floating-Point Numbers (Dragon4) | Zlib |
| Printing Floating-point Numbers (Grisu3) | BSD-3-Clause |
| RapidJSON | MIT |
| remote stack unwind (https://github.com/llvm/llvm-project/blob/main/lldb/source/Symbol/CompactUnwindInfo.cpp) | Apache-2.0 WITH LLVM-exception |
| RFC 3492 | LicenseRef-IETF-RFC-Notice |
| SharpFuzz and related samples | MIT |
| Slicing-by-8 | LicenseRef-BSD-Unspecified |
| sse4-strstr (https://github.com/WojciechMula/sse4-strstr) | BSD-2-Clause |
| The C++ REST SDK | MIT |
| The LLVM Compiler Infrastructure | NCSA |
| the Teddy multi-substring searching implementation | MIT |
| Unicode data | Unicode-DFS-2016 |
| vectorized base64 encoding / decoding | BSD-2-Clause |
| vectorized hex parsing | BSD-2-Clause |
| vectorized sorting code | MIT |
| W3C | W3C-20150513 |
| Xamarin and Novell | MIT |
| xoshiro RNGs | CC0-1.0 |
| xxHash | BSD-2-Clause |
| zlib-ng | Zlib |

The base images also contain a Linux distribution userland (Ubuntu, Debian or Alpine); those distributions ship their own package sets under their own licenses, as documented by each distribution.

## QuestPDF

ArggonStores uses [QuestPDF](https://www.questpdf.com/) for PDF generation.
QuestPDF is **not** open source: it is source-available software distributed
under its own licenses (Community, Professional and Enterprise), as described
in the License Selection Guide bundled with the package (`LICENSE.md`).

Under the QuestPDF Community License, QuestPDF may be used at no charge by
individuals, for learning and evaluation, by charitable organisations, by
academic institutions, by open-source projects distributed under an
OSI-approved license, and by organisations with annual gross revenue under
USD 1,000,000; the bundled guide states the exact eligibility rules and
exclusions. Any organisation that does not qualify for the Community License
must obtain a paid QuestPDF license (Professional or Enterprise) from
[QuestPDF](https://www.questpdf.com/license/) before production use. This
applies to commercial licensees of ArggonStores as well: acquiring the
ArggonStores Commercial License does not cover QuestPDF, and an organization
that exceeds the Community License threshold needs its own QuestPDF license.

The Community License requires keeping QuestPDF's proprietary notices intact
and does not grant the right to redistribute QuestPDF in source form; the
license texts prevail over any summary, including this one.

- Package: QuestPDF
- License: QuestPDF Community License (source-available)
- Terms: https://www.questpdf.com/license/

QuestPDF — Marcin Ziąbek, QuestPDF contributors

The QuestPDF package additionally bundles native dependencies (Skia, HarfBuzz, libpng, libjpeg-turbo, expat, zlib, libwebp, wuffs, libgrapheme, qpdf) whose licenses are shipped inside the package under `ExternalDependencyLicenses/`.

## Frontend assets

The web image bundles the following assets with the web application. For each one the license file, or the file that carries the notice, is in this repository and is published with it.

- **Tailwind CSS (v4, compiled at build time by @tailwindcss/cli)** — MIT — declared in `src/blazor/ArggonStores.Web/package.json`; its output is published as `wwwroot/css/app.css`
- **Manrope font (manrope-latin.woff2, manrope-latin-ext.woff2)** — SIL Open Font License 1.1 — license file `src/blazor/ArggonStores.Web/wwwroot/fonts/LICENSE-manrope.txt`
- **Inter font (inter-latin.woff2, inter-latin-ext.woff2)** — SIL Open Font License 1.1 — license file `src/blazor/ArggonStores.Web/wwwroot/fonts/LICENSE-inter.txt`
- **Material Symbols font (material-symbols-outlined.woff2)** — Apache-2.0 — license file `src/blazor/ArggonStores.Web/wwwroot/fonts/LICENSE-material-symbols.txt`
- **pdf.js (PDF rendering)** — Apache-2.0 — vendored as `src/blazor/ArggonStores.Web/wwwroot/lib/pdfjs/pdf.mjs` and `pdf.worker.mjs`, which carry the Apache-2.0 notice in their headers

