#!/usr/bin/env python3
"""Generate THIRD-PARTY-NOTICES.md for the ArggonStores container images.
The generator is deterministic and dependency free (Python 3 standard library
only). It reads the Dockerfiles published by ``.github/workflows/release.yml``,
takes the projects they publish with ``dotnet publish``, reads each project's
``obj/project.assets.json`` produced by ``dotnet restore``, walks its direct
dependencies (packages and project references alike) and everything below
them for the target framework, and resolves one license per package from the
nuspec stored in the local NuGet cache.

What ships and what does not is declared in this script, never inferred from
the machine, and the generator fails with a clear message when the restored
graph or a package on disk contradicts the declaration:

  - A package with a ``lib`` folder is listed. Its license is read from the
    nuspec of the exact restored version; the generator never reads another
    version.
  - A package without a ``lib`` folder is listed only when it is declared in
    ``SHIPPED_CONTENT_PACKAGES``, with the content the images carry.
  - A package declared in ``DECLARED_EXCLUSIONS`` is not listed. The claim of
    its declaration (no runtime library, development dependency, or runtime
    output that a publish never carries) is verified against the restored
    package. A development dependency is left out together with everything
    that only it brings in; the dependencies of every other excluded package
    are still walked, because a meta package without assemblies can bring in
    components that do ship.

The generated file enumerates the declared exclusions by name and reason, so
the output does not change with the SDK band or the build configuration: the
10.0.1xx band, for example, adds an implicit hot-reload package to Debug
restores that later bands carry inside the SDK.

License resolution order per listed package:
  1. ``<license type="expression">`` in the nuspec; the expression must be one
     of the canonical open-source licenses carried by this script.
  2. ``<license type="file">`` in the nuspec; only packages listed in
     ``CUSTOM_FILE_LICENSES`` are accepted (QuestPDF today) and they get their
     own section instead of a canonical license text.
  3. No license node, or only ``<licenseUrl>``: the package must appear in
     ``REPOSITORY_EXCEPTIONS`` with the license and the verified source.

Anything else makes the script fail with a clear message. Expressions that are
copyleft or otherwise incompatible with AGPL-3.0 also make the script fail
unless they are listed as an exception, which keeps the distribution of the
container images compatible with the AGPL-3.0 licensing of ArggonStores.

The ``FROM`` lines of the published Dockerfiles and the programs they install
with ``apt-get`` are declared in ``BASE_IMAGES`` and ``BUNDLED_PROGRAMS``. A
published project whose graph contains a package of ``RUNTIME_PACK_MARKERS``
places a runtime pack in its image and must have an entry in
``RUNTIME_COMPONENTS``; an undeclared base image, program or runtime makes the
generator fail until its license is verified and recorded.

The third-party notices bundled by a runtime pack are neither reproduced in the
generated file nor summarised from memory. The image that ships the pack
carries an exact copy of its ``THIRD-PARTY-NOTICES.TXT`` at the path declared
as ``notices_in_image`` in ``RUNTIME_COMPONENTS``, and ``RUNTIME_PACK_PIN_PATH``
pins what that file contains: the digest of its introduction and, for each
notice, its title, the license identifier read from it and the digests of the
text it has carried in the runtime versions seen so far, because the SDK bands
in use restore different runtime versions of the same pack. ``since`` and
``until`` record the runtime versions between which a notice is expected. A
notice that appears or disappears, or whose text changes, makes the generator
fail, in ``--check`` mode too. Running it with ``--refresh-runtime-pack``
records the file of the pack on disk; a notice that appears that way gets no
license identifier, and the generator keeps failing until one is written for
it in the pinned file.
"""
import difflib
import hashlib
import json
import os
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUTPUT_PATH = ROOT / "THIRD-PARTY-NOTICES.md"
RELEASE_WORKFLOW_PATH = ROOT / ".github" / "workflows" / "release.yml"

NUGET_CACHE = Path(
    os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget" / "packages")
).expanduser()

FIRST_PARTY_PREFIX = "arggonstores."
OUTPUT_NAME = "THIRD-PARTY-NOTICES.md"

LICENSE_ORDER = ["MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "PostgreSQL"]

INCOMPATIBLE_EXPRESSIONS = (
    "AGPL-",
    "GPL-",
    "LGPL-",
    "CDDL",
    "EPL-",
    "EUPL-",
    "MS-PL",
    "MS-RL",
    "SSPL",
    "Cecill",
    "MPL-",
)

REPOSITORY_EXCEPTIONS = {
    "erroror": {
        "license": "MIT",
        "source": "https://github.com/error-or/error-or/blob/main/LICENSE.md",
        "reason": "the nuspec declares no license node; the repository LICENSE file is MIT",
    },
    "mercadopago-sdk": {
        "license": "MIT",
        "source": "https://github.com/mercadopago/dx-dotnet/blob/master/LICENSE",
        "reason": "the nuspec only carries a licenseUrl; the repository LICENSE file is MIT",
    },
}

CUSTOM_FILE_LICENSES = {
    "questpdf": {
        "title": "QuestPDF Community License",
        "file": "LICENSE.md",
        "url": "https://www.questpdf.com/license/",
    }
}

SHIPPED_CONTENT_PACKAGES = {
    "microsoft.aspnetcore.app.internal.assets": {
        "content": "ships blazor.webassembly.js into wwwroot/_framework of the web image",
    },
}

DECLARED_EXCLUSIONS = {
    "microsoft.aspnetcore.components.analyzers": {
        "id": "Microsoft.AspNetCore.Components.Analyzers",
        "kind": "no-runtime-library",
        "reason": "Roslyn analyzers: they run in the compiler and contribute no file to the published output",
    },
    "microsoft.aspnetcore.components.webassembly.devserver": {
        "id": "Microsoft.AspNetCore.Components.WebAssembly.DevServer",
        "kind": "no-runtime-library",
        "reason": "development server used by dotnet run; its tools are not published",
    },
    "microsoft.dotnet.hotreload.webassembly.browser": {
        "id": "Microsoft.DotNet.HotReload.WebAssembly.Browser",
        "kind": "runtime-not-published",
        "reason": (
            "browser hot-reload shim that only Debug builds reference: the 10.0.1xx SDK band adds it "
            "as an implicit package, later bands carry it inside the SDK, and a Release publish "
            "copies none of it"
        ),
    },
    "microsoft.entityframeworkcore.analyzers": {
        "id": "Microsoft.EntityFrameworkCore.Analyzers",
        "kind": "no-runtime-library",
        "reason": "Roslyn analyzers: they run in the compiler and contribute no file to the published output",
    },
    "microsoft.entityframeworkcore.design": {
        "id": "Microsoft.EntityFrameworkCore.Design",
        "kind": "development-dependency",
        "reason": (
            "design-time components for the Entity Framework Core tools; the nuspec marks it as a "
            "development dependency, so it and everything below it are design-time only"
        ),
    },
    "microsoft.extensions.apidescription.server": {
        "id": "Microsoft.Extensions.ApiDescription.Server",
        "kind": "development-dependency",
        "reason": (
            "MSBuild tasks for build-time OpenAPI document generation; the nuspec marks it as a "
            "development dependency, so it and everything below it are design-time only"
        ),
    },
    "microsoft.net.illink.tasks": {
        "id": "Microsoft.NET.ILLink.Tasks",
        "kind": "no-runtime-library",
        "reason": "MSBuild tasks that run the IL linker on the build machine",
    },
    "microsoft.net.sdk.webassembly.pack": {
        "id": "Microsoft.NET.Sdk.WebAssembly.Pack",
        "kind": "no-runtime-library",
        "reason": (
            "build targets of the Blazor WebAssembly SDK; the only file it adds to a publish is "
            "web.config at the publish root, which the web image does not copy"
        ),
    },
    "swashbuckle.aspnetcore": {
        "id": "Swashbuckle.AspNetCore",
        "kind": "no-runtime-library",
        "reason": (
            "meta package without assemblies; its components Swashbuckle.AspNetCore.Swagger, "
            "Swashbuckle.AspNetCore.SwaggerGen and Swashbuckle.AspNetCore.SwaggerUI are listed "
            "individually"
        ),
    },
}

FRONTEND_ASSETS = [
    (
        "Tailwind CSS (v4, compiled at build time by @tailwindcss/cli)",
        "MIT",
        "declared in `src/blazor/ArggonStores.Web/package.json`; its output is published as `wwwroot/css/app.css`",
    ),
    (
        "Manrope font (manrope-latin.woff2, manrope-latin-ext.woff2)",
        "SIL Open Font License 1.1",
        "license file `src/blazor/ArggonStores.Web/wwwroot/fonts/LICENSE-manrope.txt`",
    ),
    (
        "Inter font (inter-latin.woff2, inter-latin-ext.woff2)",
        "SIL Open Font License 1.1",
        "license file `src/blazor/ArggonStores.Web/wwwroot/fonts/LICENSE-inter.txt`",
    ),
    (
        "Material Symbols font (material-symbols-outlined.woff2)",
        "Apache-2.0",
        "license file `src/blazor/ArggonStores.Web/wwwroot/fonts/LICENSE-material-symbols.txt`",
    ),
    (
        "pdf.js (PDF rendering)",
        "Apache-2.0",
        "vendored as `src/blazor/ArggonStores.Web/wwwroot/lib/pdfjs/pdf.mjs` and `pdf.worker.mjs`, "
        "which carry the Apache-2.0 notice in their headers",
    ),
]

BASE_IMAGES = {
    "mcr.microsoft.com/dotnet/sdk:11.0": {
        "component": ".NET SDK",
        "license": "MIT",
        "source": "https://github.com/dotnet/sdk/blob/main/LICENSE.TXT",
        "ships": False,
    },
    "node:26-alpine": {
        "component": "Node.js",
        "license": "MIT",
        "source": "https://github.com/nodejs/node/blob/main/LICENSE",
        "ships": False,
    },
    "mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra": {
        "component": ".NET runtime and ASP.NET Core",
        "license": "MIT",
        "source": (
            "https://github.com/dotnet/aspnetcore/blob/main/LICENSE.txt and "
            "https://github.com/dotnet/runtime/blob/main/LICENSE.TXT"
        ),
        "ships": True,
        "ships_in": "the api and db-scripts images",
    },
    "nginx:1.31-alpine": {
        "component": "nginx",
        "license": "BSD-2-Clause",
        "source": "https://nginx.org/LICENSE and https://github.com/nginx/nginx/blob/master/LICENSE",
        "ships": True,
        "ships_in": "the web image",
    },
    "busybox:musl": {
        "component": "BusyBox",
        "license": "GPL-2.0-only",
        "source": "https://www.busybox.net/license.html",
        "ships": True,
        "ships_in": "the api image, as the /usr/bin/busybox healthcheck binary",
    },
    "postgres:16-bookworm": {
        "component": "PostgreSQL",
        "license": "PostgreSQL License",
        "source": "https://www.postgresql.org/about/licence/",
        "ships": True,
        "ships_in": "the backup image",
    },
}

BUNDLED_PROGRAMS = {
    "age": {
        "component": "age",
        "license": "BSD-3-Clause",
        "source": "https://github.com/FiloSottile/age/blob/main/LICENSE",
        "ships_in": "the backup image (installed with apt-get)",
    },
    "rclone": {
        "component": "rclone",
        "license": "MIT",
        "source": "https://github.com/rclone/rclone/blob/master/COPYING",
        "ships_in": "the backup image (installed with apt-get)",
    },
}

RUNTIME_PACK_MARKERS = (
    "microsoft.aspnetcore.components.webassembly",
)

RUNTIME_COMPONENTS = {
    "src/blazor/ArggonStores.Web": {
        "component": (
            "Blazor WebAssembly runtime: the .NET runtime and base class libraries compiled to "
            "WebAssembly (dotnet.native.wasm), the JavaScript glue (dotnet.js, dotnet.runtime.js) "
            "and the ICU data, published under wwwroot/_framework by the "
            "Microsoft.NETCore.App.Runtime.Mono.browser-wasm runtime pack"
        ),
        "license": "MIT",
        "ships_in": "the web image",
        "source": "https://github.com/dotnet/runtime/blob/main/LICENSE.TXT",
        "notices_in_image": "/usr/share/arggonstores/THIRD-PARTY-NOTICES.runtime-pack.txt",
    },
}

RUNTIME_PACK_ID = "Microsoft.NETCore.App.Runtime.Mono.browser-wasm"
RUNTIME_PACK_NOTICES_FILE = "THIRD-PARTY-NOTICES.TXT"
RUNTIME_PACK_PIN_PATH = Path(__file__).resolve().parent / "runtime-pack-notices.json"
RUNTIME_PACK_HEADING = re.compile(r"^(?:License notice|Third party notice|License|Notice) for (.+)$")
NOTICE_RULE = re.compile(r"-{3,}")
RUNTIME_VERSION = re.compile(r"(\d+)\.(\d+)\.(\d+)(-[0-9A-Za-z.-]+)?")
LICENSE_IDENTIFIER = re.compile(r"[A-Za-z0-9.\-]+(?: WITH [A-Za-z0-9.\-]+)?")
PUBLISH_COMMAND = re.compile(r"dotnet\s+publish\s+(\S+\.csproj)")
ASSETS = {}

QUESTPDF_SECTION = """## QuestPDF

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
"""

MIT_TEXT = """MIT License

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
"""

APACHE_TEXT = """                                 Apache License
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
"""

BSD2_TEXT = """Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice,
   this list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE
LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR
CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF
SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS
INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN
CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE)
ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
POSSIBILITY OF SUCH DAMAGE.
"""

BSD3_TEXT = """Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice,
   this list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its contributors
   may be used to endorse or promote products derived from this software
   without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE
LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR
CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF
SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS
INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN
CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE)
ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
POSSIBILITY OF SUCH DAMAGE.
"""

POSTGRESQL_TEXT = """PostgreSQL Database Management System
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
"""

LICENSE_TEXTS = {
    "MIT": MIT_TEXT,
    "Apache-2.0": APACHE_TEXT,
    "BSD-2-Clause": BSD2_TEXT,
    "BSD-3-Clause": BSD3_TEXT,
    "PostgreSQL": POSTGRESQL_TEXT,
}


class NoticeError(Exception):
    pass


def local_name(tag):
    return tag.rsplit("}", 1)[-1]


def nuspec_elements(root, name):
    for element in root.iter():
        if local_name(element.tag) == name:
            yield element


def package_dir(package_id, version):
    base = NUGET_CACHE / package_id.lower() / version
    if not base.is_dir():
        raise NoticeError(
            f"{package_id} {version} is not in the NuGet cache at {base}; the generator reads the "
            "exact restored version and never another one"
        )
    return base


def read_nuspec(package_id, version):
    base = package_dir(package_id, version)
    for candidate in (base / f"{package_id}.nuspec", base / f"{package_id.lower()}.nuspec"):
        if candidate.is_file():
            return ET.parse(candidate).getroot()
    return None


def package_has_runtime_lib(package_id, version):
    return (package_dir(package_id, version) / "lib").is_dir()


def nuspec_info(package_id, version):
    root = read_nuspec(package_id, version)
    if root is None:
        raise NoticeError(
            f"the nuspec of {package_id} {version} is not in {package_dir(package_id, version)}"
        )
    license_expression = None
    license_file = None
    license_url = None
    copyright_line = None
    development_dependency = False
    for element in nuspec_elements(root, "license"):
        kind = element.get("type")
        content = (element.text or "").strip()
        if kind == "expression":
            license_expression = content
        elif kind == "file":
            license_file = content
    for element in nuspec_elements(root, "licenseUrl"):
        license_url = (element.text or "").strip() or license_url
    for element in nuspec_elements(root, "copyright"):
        copyright_line = (element.text or "").strip() or copyright_line
    for element in nuspec_elements(root, "developmentDependency"):
        if (element.text or "").strip().lower() == "true":
            development_dependency = True
    return {
        "expression": license_expression,
        "file": license_file,
        "url": license_url,
        "copyright": copyright_line,
        "development": development_dependency,
    }


def dockerfile_projects(dockerfile):
    path = ROOT / dockerfile
    if not path.is_file():
        raise NoticeError(f"dockerfile from release workflow not found: {dockerfile}")
    projects = []
    for csproj in PUBLISH_COMMAND.findall(path.read_text(encoding="utf-8")):
        project_path = ROOT / csproj
        if not project_path.is_file():
            raise NoticeError(f"csproj published by {dockerfile} not found: {csproj}")
        entry = str(project_path.parent.relative_to(ROOT)).replace("\\", "/")
        if entry not in projects:
            projects.append(entry)
    return projects


def published_projects():
    projects = []
    for dockerfile in published_dockerfiles():
        for entry in dockerfile_projects(dockerfile):
            if entry not in projects:
                projects.append(entry)
    if not projects:
        raise NoticeError("no .NET project is published by the Dockerfiles of the release workflow")
    return sorted(projects)


def matching_entries(entries, package_id):
    lowered = package_id.lower() + "/"
    return [key for key in entries if key.lower().startswith(lowered)]


def assets_of(project_dir):
    assets_path = ROOT / project_dir / "obj" / "project.assets.json"
    if not assets_path.is_file():
        raise NoticeError(
            f"missing {assets_path.relative_to(ROOT)}; run 'dotnet restore ArggonStores.slnx' first"
        )
    if project_dir not in ASSETS:
        ASSETS[project_dir] = json.loads(assets_path.read_text(encoding="utf-8"))
    return ASSETS[project_dir]


def load_dependency_graph(project_dir):
    assets = assets_of(project_dir)
    targets = assets.get("targets", {})
    framework = next((key for key in targets if "/" not in key and key.startswith("net")), None)
    if framework is None:
        raise NoticeError(f"no target framework group found in {assets_path.relative_to(ROOT)}")
    entries = targets[framework]
    groups = assets.get("projectFileDependencyGroups", {})
    declared = groups.get(framework) or groups.get(framework.split("/")[0]) or []
    if not declared:
        raise NoticeError(
            f"no direct dependencies found for {framework} in {assets_path.relative_to(ROOT)}"
        )
    direct = set()
    for spec in declared:
        package_id = spec.split()[0]
        keys = matching_entries(entries, package_id)
        if not keys:
            raise NoticeError(
                f"dependency {package_id} of {project_dir} is missing from the restore targets"
            )
        direct.update(keys)
    return entries, direct


def verify_exclusion(package_id, version, exclusion, info):
    kind = exclusion["kind"]
    has_lib = package_has_runtime_lib(package_id, version)
    if kind == "development-dependency" and not info["development"]:
        raise NoticeError(
            f"{package_id} {version} is declared as a development dependency in DECLARED_EXCLUSIONS "
            "but its nuspec no longer marks it as one; decide whether it ships and update its "
            "declaration in scripts/oss/third-party-notices.py"
        )
    if kind == "no-runtime-library" and has_lib:
        raise NoticeError(
            f"{package_id} {version} is declared without a runtime library in DECLARED_EXCLUSIONS "
            "but the restored package carries a lib folder; decide whether it ships and update its "
            "declaration in scripts/oss/third-party-notices.py"
        )
    if kind == "runtime-not-published" and not has_lib:
        raise NoticeError(
            f"{package_id} {version} is declared as runtime output that is never published but the "
            "restored package carries no lib folder; update its declaration in "
            "scripts/oss/third-party-notices.py"
        )


def collect_packages(entries, roots):
    packages = {}
    shipped_notes = {}
    seen_exclusions = set()
    pending = list(roots)
    visited = set()
    while pending:
        key = pending.pop()
        if key in visited:
            continue
        visited.add(key)
        entry = entries.get(key, {})
        package_id, version = key.rsplit("/", 1)
        lowered = package_id.lower()
        if lowered.startswith(FIRST_PARTY_PREFIX):
            pending.extend(resolve_dependencies(entries, entry))
            continue
        info = nuspec_info(package_id, version)
        exclusion = DECLARED_EXCLUSIONS.get(lowered)
        if exclusion is not None:
            verify_exclusion(package_id, version, exclusion, info)
            seen_exclusions.add(lowered)
            if exclusion["kind"] != "development-dependency":
                pending.extend(resolve_dependencies(entries, entry))
            continue
        if info["development"]:
            raise NoticeError(
                f"{package_id} {version} is a development dependency but is not declared in "
                "DECLARED_EXCLUSIONS of scripts/oss/third-party-notices.py; declare it with its "
                "reason"
            )
        pending.extend(resolve_dependencies(entries, entry))
        has_lib = package_has_runtime_lib(package_id, version)
        shipped = SHIPPED_CONTENT_PACKAGES.get(lowered)
        if has_lib and shipped is not None:
            raise NoticeError(
                f"{package_id} {version} is declared in SHIPPED_CONTENT_PACKAGES as a package "
                "without a runtime library but the restored package carries a lib folder; update "
                "its declaration in scripts/oss/third-party-notices.py"
            )
        if not has_lib and shipped is None:
            raise NoticeError(
                f"{package_id} {version} carries no runtime library and is declared neither in "
                "SHIPPED_CONTENT_PACKAGES nor in DECLARED_EXCLUSIONS of "
                "scripts/oss/third-party-notices.py; check whether any of its files reaches the "
                "published output and declare it accordingly"
            )
        packages[lowered] = (package_id, version, info)
        if shipped is not None:
            shipped_notes[lowered] = shipped["content"]
    return packages, shipped_notes, seen_exclusions


def resolve_dependencies(entries, entry):
    resolved = []
    for dependency in entry.get("dependencies", {}):
        keys = matching_entries(entries, dependency)
        if not keys:
            raise NoticeError(
                f"dependency {dependency} was not restored into the target framework graph"
            )
        resolved.extend(keys)
    return resolved


def resolve_license(package_id, version, info):
    lowered = package_id.lower()
    if info["expression"]:
        expression = info["expression"]
        if lowered in REPOSITORY_EXCEPTIONS:
            exception = REPOSITORY_EXCEPTIONS[lowered]
            return exception["license"], exception
        if expression not in LICENSE_TEXTS:
            if any(expression.startswith(prefix) for prefix in INCOMPATIBLE_EXPRESSIONS):
                raise NoticeError(
                    f"{package_id} {version} declares license expression '{expression}' which is "
                    "copyleft or otherwise incompatible with AGPL-3.0; add it to the exceptions "
                    "table in scripts/oss/third-party-notices.py only with a written legal decision"
                )
            raise NoticeError(
                f"{package_id} {version} declares license expression '{expression}' which is not in "
                "the canonical license table of scripts/oss/third-party-notices.py; extend the table "
                "or record the package as an exception with its verified source"
            )
        return expression, None
    if info["file"]:
        custom = CUSTOM_FILE_LICENSES.get(lowered)
        if custom is None:
            raise NoticeError(
                f"{package_id} {version} declares a license file ('{info['file']}') that is not a "
                "canonical open-source license; add the package to CUSTOM_FILE_LICENSES in "
                "scripts/oss/third-party-notices.py with its own notice section"
            )
        license_path = package_dir(lowered, version) / custom["file"]
        if not license_path.is_file():
            raise NoticeError(f"license file {custom['file']} not found for {package_id} {version}")
        return custom, None
    exception = REPOSITORY_EXCEPTIONS.get(lowered)
    if exception:
        return exception["license"], exception
    if info["url"]:
        raise NoticeError(
            f"{package_id} {version} only declares licenseUrl '{info['url']}'; verify the license in "
            "the package repository and add it to REPOSITORY_EXCEPTIONS in "
            "scripts/oss/third-party-notices.py"
        )
    raise NoticeError(
        f"{package_id} {version} declares no license in its nuspec; verify the package repository "
        "and add it to REPOSITORY_EXCEPTIONS in scripts/oss/third-party-notices.py"
    )


def build_inventory():
    packages = {}
    shipped_notes = {}
    seen_exclusions = set()
    graphs = {}
    for project_dir in published_projects():
        entries, direct = load_dependency_graph(project_dir)
        graphs[project_dir] = entries
        project_packages, project_shipped, project_exclusions = collect_packages(entries, direct)
        for lowered, value in project_packages.items():
            occurrences = packages.setdefault(lowered, [])
            if any(existing[1] == value[1] for existing in occurrences):
                continue
            occurrences.append(value)
        shipped_notes.update(project_shipped)
        seen_exclusions.update(project_exclusions)
    return packages, shipped_notes, seen_exclusions, graphs


def verify_runtime_components(graphs):
    undeclared = sorted(set(RUNTIME_COMPONENTS) - set(graphs))
    if undeclared:
        raise NoticeError(
            "runtime components are declared in RUNTIME_COMPONENTS for projects that no Dockerfile "
            "publishes: " + ", ".join(undeclared)
        )
    marker_list = ", ".join(RUNTIME_PACK_MARKERS)
    rows = []
    for project_dir in sorted(graphs):
        names = {key.rsplit("/", 1)[0].lower() for key in graphs[project_dir]}
        markers = [marker for marker in RUNTIME_PACK_MARKERS if marker in names]
        declared = RUNTIME_COMPONENTS.get(project_dir)
        if markers and declared is None:
            raise NoticeError(
                f"{project_dir} depends on {markers[0]}, so its publish output carries a runtime "
                "pack, but no runtime component is declared for it in RUNTIME_COMPONENTS of "
                "scripts/oss/third-party-notices.py; verify its license and declare it"
            )
        if declared is not None and not markers:
            raise NoticeError(
                f"{project_dir} has a runtime component declared in RUNTIME_COMPONENTS but its "
                f"graph contains none of the packages that publish a runtime pack ({marker_list}); "
                "the declaration is stale"
            )
        if declared is not None:
            rows.append(declared)
    return rows


def notice_name(title):
    return re.sub(r"^.+? for (?=.+$)", "", title)


def runtime_version_key(version):
    match = RUNTIME_VERSION.fullmatch(str(version))
    if match is None:
        raise NoticeError(f"'{version}' is not a runtime pack version the generator can compare")
    return tuple(int(part) for part in match.groups()[:3]) + (0 if match.group(4) else 1,)


def is_runtime_version(version):
    return isinstance(version, str) and RUNTIME_VERSION.fullmatch(version) is not None


def runtime_pack_restore(project_dir):
    assets = assets_of(project_dir)
    for framework in assets.get("project", {}).get("frameworks", {}).values():
        for download in framework.get("downloadDependencies", []):
            if download.get("name", "").lower() != RUNTIME_PACK_ID.lower():
                continue
            match = re.fullmatch(r"\[(\S+), (\S+)\]", str(download.get("version", "")))
            if match is None or match.group(1) != match.group(2):
                raise NoticeError(
                    f"the restore of {project_dir} downloads {RUNTIME_PACK_ID} as "
                    f"'{download.get('version')}', which does not name one version"
                )
            return match.group(1), list(assets.get("packageFolders", {}))
    return None


def runtime_pack_notices_file(version, folders):
    relative = Path(RUNTIME_PACK_ID.lower()) / version / RUNTIME_PACK_NOTICES_FILE
    folders = list(dict.fromkeys([*folders, str(NUGET_CACHE)]))
    for folder in folders:
        candidate = Path(folder) / relative
        if candidate.is_file():
            return candidate
    raise NoticeError(
        f"{RUNTIME_PACK_ID} {version} is not in the NuGet cache (looked in "
        + " and ".join(folders)
        + "); run 'dotnet restore ArggonStores.slnx' first"
    )


def notice_digest(text):
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def parse_notices(text):
    lines = text.split("\n")
    starts = []
    index = 0
    while index < len(lines):
        if RUNTIME_PACK_HEADING.match(lines[index]):
            if index + 1 < len(lines) and NOTICE_RULE.fullmatch(lines[index + 1]):
                starts.append((index, 1))
            elif (
                index + 2 < len(lines)
                and lines[index + 1].strip()
                and not RUNTIME_PACK_HEADING.match(lines[index + 1])
                and NOTICE_RULE.fullmatch(lines[index + 2])
            ):
                starts.append((index, 2))
                index += 1
        index += 1
    first = starts[0][0] if starts else len(lines)
    notices = {"preamble": notice_digest("\n".join(lines[:first])), "components": []}
    for position, (start, title_lines) in enumerate(starts):
        end = starts[position + 1][0] if position + 1 < len(starts) else len(lines)
        title = " ".join(part.strip() for part in lines[start:start + title_lines])
        notices["components"].append(
            {
                "title": title,
                "name": notice_name(title),
                "line": start + 1,
                "digest": notice_digest("\n".join(lines[start:end])),
            }
        )
    return notices


def read_runtime_pack_notices(path):
    try:
        text = path.read_bytes().decode("utf-8-sig")
    except UnicodeDecodeError as error:
        raise NoticeError(f"{path} is not UTF-8 text: {error}") from None
    return parse_notices(text.replace("\r\n", "\n"))


def load_runtime_pack_pin(refresh):
    pin_path = RUNTIME_PACK_PIN_PATH.relative_to(ROOT)
    if not RUNTIME_PACK_PIN_PATH.is_file():
        if refresh:
            return {"preamble": "", "components": []}
        raise NoticeError(f"{pin_path} is missing; it pins the notices of {RUNTIME_PACK_ID}")
    try:
        return json.loads(RUNTIME_PACK_PIN_PATH.read_text(encoding="utf-8"))
    except json.JSONDecodeError as error:
        raise NoticeError(f"{pin_path} is not valid JSON: {error}") from None


def validate_runtime_pack_pin(pinned):
    pin_path = RUNTIME_PACK_PIN_PATH.relative_to(ROOT)
    if (
        not isinstance(pinned, dict)
        or not isinstance(pinned.get("preamble"), str)
        or not isinstance(pinned.get("components"), list)
    ):
        raise NoticeError(
            f"{pin_path} must hold the digest of the introduction of the file and a list of notices"
        )
    titles = set()
    for component in pinned["components"]:
        title = component.get("title") if isinstance(component, dict) else None
        if not isinstance(title, str) or not title or title in titles:
            raise NoticeError(f"every notice in {pin_path} needs a title of its own; check {title!r}")
        titles.add(title)
        for field in ("since", "until"):
            if component.get(field) is not None and not is_runtime_version(component[field]):
                raise NoticeError(f"the {field} of {title!r} in {pin_path} is not a runtime pack version")
        notices = component.get("notices")
        if not isinstance(notices, dict) or not notices or any(
            not re.fullmatch(r"[0-9a-f]{64}", digest) or not is_runtime_version(version)
            for digest, version in notices.items()
        ):
            raise NoticeError(
                f"the notices of {title!r} in {pin_path} must map the SHA-256 of each known text to "
                "the runtime version that carried it"
            )
        licenses = component.get("license", [])
        if licenses is None:
            continue
        if not isinstance(licenses, list) or not licenses or any(
            not isinstance(item, str) or not LICENSE_IDENTIFIER.fullmatch(item) for item in licenses
        ):
            raise NoticeError(f"the license of {title!r} in {pin_path} must be a list of SPDX identifiers")


def expected_in_runtime_pack(component, version_key):
    since = component.get("since")
    until = component.get("until")
    if since is not None and version_key < runtime_version_key(since):
        return False
    return until is None or version_key < runtime_version_key(until)


def runtime_pack_differences(live, pinned, version_key):
    problems = []
    pinned_by_title = {component["title"]: component for component in pinned["components"]}
    for component in live["components"]:
        pin = pinned_by_title.get(component["title"])
        where = f"{component['name']!r} (line {component['line']})"
        if pin is None:
            problems.append(f"added: {where}")
        elif component["digest"] not in pin["notices"]:
            problems.append(f"text changed: {where}")
        elif pin.get("until") is not None and version_key >= runtime_version_key(pin["until"]):
            problems.append(f"back after being recorded as gone: {where}")
    live_titles = {component["title"] for component in live["components"]}
    for pin in pinned["components"]:
        if pin["title"] not in live_titles and expected_in_runtime_pack(pin, version_key):
            problems.append(f"removed: {notice_name(pin['title'])!r}")
    if live["preamble"] != pinned["preamble"]:
        problems.append("the introduction of the file changed")
    return problems


def refresh_runtime_pack_pin(live, pinned, version, version_key):
    recorded = [
        runtime_version_key(recorded_version)
        for component in pinned["components"]
        for recorded_version in component["notices"].values()
    ]
    oldest = min(recorded) if recorded else None
    newest = max(recorded) if recorded else None
    report = []
    pinned_by_title = {component["title"]: component for component in pinned["components"]}
    for component in live["components"]:
        pin = pinned_by_title.get(component["title"])
        if pin is None:
            pin = {"title": component["title"], "license": None, "notices": {}}
            if oldest is not None and oldest < version_key:
                pin["since"] = version
            pinned["components"].append(pin)
            report.append(
                f"added, it needs a license identifier: {component['name']!r} (line {component['line']})"
            )
        if component["digest"] not in pin["notices"]:
            if pin["notices"]:
                report.append(
                    f"text changed, the license identifier was kept: {component['name']!r} "
                    f"(line {component['line']})"
                )
            pin["notices"][component["digest"]] = version
        if pin.get("until") is not None and version_key >= runtime_version_key(pin["until"]):
            del pin["until"]
        if pin.get("since") is not None and version_key < runtime_version_key(pin["since"]):
            pin["since"] = version
    live_titles = {component["title"] for component in live["components"]}
    for pin in pinned["components"]:
        if pin["title"] in live_titles or not expected_in_runtime_pack(pin, version_key):
            continue
        if newest is not None and version_key < newest:
            pin["since"] = min(pin["notices"].values(), key=runtime_version_key)
        else:
            pin["until"] = version
        report.append(f"absent from {version}: {notice_name(pin['title'])!r}")
    pinned["preamble"] = live["preamble"]
    pinned["components"] = [
        {key: component[key] for key in ("title", "license", "since", "until", "notices") if key in component}
        for component in sorted(
            pinned["components"], key=lambda component: notice_name(component["title"]).lower()
        )
    ]
    for component in pinned["components"]:
        component["notices"] = dict(
            sorted(component["notices"].items(), key=lambda item: (runtime_version_key(item[1]), item[0]))
        )
    RUNTIME_PACK_PIN_PATH.write_text(
        json.dumps(pinned, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n"
    )
    return report


def verify_runtime_pack_notices_in_image(dockerfile, image_path):
    stages = []
    copies = []
    for line in (ROOT / dockerfile).read_text(encoding="utf-8").splitlines():
        tokens = line.split()
        if tokens and tokens[0].upper() == "FROM":
            words = [token for token in tokens[1:] if not token.startswith("--")]
            stages.append(words[-1] if len(words) > 2 and words[-2].upper() == "AS" else words[0])
            copies = []
        elif tokens and tokens[0].upper() == "COPY" and tokens[-1] == image_path:
            copies.append(tokens)
    earlier = set(stages[:-1])
    for tokens in copies:
        source = [token[len("--from="):].strip('"') for token in tokens if token.startswith("--from=")]
        if source and source[0] in earlier:
            return
    raise NoticeError(
        f"the final stage of {dockerfile} does not copy the notices of the runtime pack to {image_path} "
        "from an earlier stage; the image has to carry the notices of the runtime pack it ships"
    )


def verify_runtime_pack(graphs, refresh):
    restoring = {}
    for project_dir in graphs:
        found = runtime_pack_restore(project_dir)
        if found is not None:
            restoring[project_dir] = found
    carrying = sorted(
        project_dir for project_dir, entry in RUNTIME_COMPONENTS.items() if entry.get("notices_in_image")
    )
    undeclared = sorted(set(restoring) - set(carrying))
    if undeclared:
        raise NoticeError(
            f"the restore of {', '.join(undeclared)} downloads {RUNTIME_PACK_ID}, so its image carries "
            "the notices of that runtime pack, but no runtime component of RUNTIME_COMPONENTS declares "
            "where in the image they are; verify the path and declare it"
        )
    stale = sorted(set(carrying) - set(restoring))
    if stale:
        raise NoticeError(
            f"a runtime component with a path for the pack notices is declared for "
            f"{', '.join(stale)} in RUNTIME_COMPONENTS, but its restore downloads no "
            f"{RUNTIME_PACK_ID}; the declaration is stale"
        )
    if not carrying:
        return {"paths": [], "components": []}
    for project_dir in carrying:
        dockerfiles = [
            name for name in published_dockerfiles() if project_dir in dockerfile_projects(name)
        ]
        if not dockerfiles:
            raise NoticeError(
                f"no Dockerfile of the release workflow publishes {project_dir}, whose image carries "
                f"the notices of {RUNTIME_PACK_ID}"
            )
        for name in dockerfiles:
            verify_runtime_pack_notices_in_image(name, RUNTIME_COMPONENTS[project_dir]["notices_in_image"])
    version, folders = restoring[carrying[0]]
    path = runtime_pack_notices_file(version, folders)
    live = read_runtime_pack_notices(path)
    pinned = load_runtime_pack_pin(refresh)
    validate_runtime_pack_pin(pinned)
    version_key = runtime_version_key(version)
    if refresh:
        for line in refresh_runtime_pack_pin(live, pinned, version, version_key):
            print(f"third-party-notices: {line}", file=sys.stderr)
        print(
            f"third-party-notices: pinned the notices of {RUNTIME_PACK_ID} {version} in "
            f"{RUNTIME_PACK_PIN_PATH.relative_to(ROOT)}"
        )
    pin_path = RUNTIME_PACK_PIN_PATH.relative_to(ROOT)
    problems = runtime_pack_differences(live, pinned, version_key)
    if problems:
        raise NoticeError(
            f"the notices of {RUNTIME_PACK_ID} {version} in {path} do not match {pin_path}:\n  - "
            + "\n  - ".join(problems)
            + "\nRead each notice, run 'python3 scripts/oss/third-party-notices.py "
            "--refresh-runtime-pack', give every added notice its license identifier in "
            f"{pin_path} and run 'python3 scripts/oss/third-party-notices.py' to regenerate "
            + OUTPUT_NAME
        )
    lines_of = {component["title"]: component["line"] for component in live["components"]}
    unlicensed = [component for component in pinned["components"] if component.get("license") is None]
    if unlicensed:
        raise NoticeError(
            "the license identifier of these notices of the runtime pack is not declared in "
            f"{pin_path}: "
            + ", ".join(
                f"{notice_name(component['title'])!r} (line {lines_of.get(component['title'], '?')})"
                for component in unlicensed
            )
            + f"; read each notice in {path}, write its SPDX identifier and run the generator again"
        )
    return {
        "paths": [
            (
                RUNTIME_COMPONENTS[project_dir]["ships_in"],
                RUNTIME_COMPONENTS[project_dir]["notices_in_image"],
            )
            for project_dir in carrying
        ],
        "components": [
            (notice_name(component["title"]).replace("|", "\\|"), component["license"])
            for component in pinned["components"]
            if component.get("until") is None
        ],
    }


def published_dockerfiles():
    workflow = RELEASE_WORKFLOW_PATH.read_text(encoding="utf-8")
    dockerfiles = re.findall(r"^\s*dockerfile:\s*(\S+)\s*$", workflow, re.MULTILINE)
    if not dockerfiles:
        raise NoticeError(f"no dockerfile entries found in {RELEASE_WORKFLOW_PATH}")
    return dockerfiles


def parse_from_images(dockerfiles):
    images = []
    for name in dockerfiles:
        dockerfile = ROOT / name
        args = {}
        for line in dockerfile.read_text(encoding="utf-8").splitlines():
            if line.startswith("ARG "):
                spec = line[4:].strip()
                if "=" in spec:
                    key, val = spec.split("=", 1)
                    args[key.strip()] = val.strip()
                continue
            if not line.startswith("FROM"):
                continue
            tokens = [token for token in line.split()[1:] if not token.startswith("--")]
            if not tokens:
                raise NoticeError(f"unparsable FROM line in {name}: {line}")
            image = re.sub(
                r"\$\{([A-Za-z_][A-Za-z0-9_]*)\}|\$([A-Za-z_][A-Za-z0-9_]*)",
                lambda match: args.get(match.group(1) or match.group(2), match.group(0)),
                tokens[0],
            )
            images.append((name, image))
    return images


def parse_apt_programs(dockerfiles):
    programs = []
    for name in dockerfiles:
        dockerfile = ROOT / name
        for line in dockerfile.read_text(encoding="utf-8").splitlines():
            match = re.search(r"apt-get(?:\s+\S+)*\s+install\s+(.+)$", line)
            if match is None:
                continue
            for token in match.group(1).split():
                if token in ("&&", "\\"):
                    break
                if token.startswith("-"):
                    continue
                programs.append((name, token.split("=", 1)[0]))
    return programs


def verify_base_components():
    base_keys = set()
    program_keys = set()
    dockerfiles = published_dockerfiles()
    for name, image in parse_from_images(dockerfiles):
        reference = image.lower()
        if reference not in BASE_IMAGES:
            raise NoticeError(
                f"base image {image} used by {name} is not declared in the BASE_IMAGES table of "
                "scripts/oss/third-party-notices.py; verify its license and declare that exact "
                "reference"
            )
        base_keys.add(reference)
    for name, program in parse_apt_programs(dockerfiles):
        if program not in BUNDLED_PROGRAMS:
            raise NoticeError(
                f"program {program} installed by {name} is not declared in the BUNDLED_PROGRAMS "
                "table of scripts/oss/third-party-notices.py; verify its license and add it"
            )
        program_keys.add(program)
    return base_keys, program_keys


def render(packages, shipped_notes, base_keys, program_keys, runtime_rows, runtime_pack):
    license_packages = {name: [] for name in LICENSE_ORDER}
    questpdf_entries = []
    for lowered, occurrences in sorted(packages.items()):
        resolved = {}
        for package_id, version, info in occurrences:
            license_key, extra = resolve_license(package_id, version, info)
            resolved.setdefault(
                "custom" if isinstance(license_key, dict) else license_key,
                (license_key, extra, package_id, version, info),
            )
            if len(resolved) > 1:
                names = ", ".join(sorted(resolved))
                raise NoticeError(f"{package_id} resolves to conflicting licenses across versions: {names}")
        license_key, extra, package_id, version, info = next(iter(resolved.values()))
        if isinstance(license_key, dict):
            questpdf_entries.append((package_id, info))
            continue
        license_packages[license_key].append((package_id, info, extra))

    lines = []
    lines.append("# Third-party notices")
    lines.append("")
    lines.append(
        "This file lists the third-party .NET packages that the ArggonStores container images "
        "(api, web and db-scripts) carry, grouped by license, the base images and programs they "
        "are built on, the frontend assets bundled with the web image, and the third-party notices "
        "of the WebAssembly runtime pack that the web image ships."
    )
    lines.append("")
    lines.append(
        "Package names are listed without version numbers on purpose: Dependabot version bumps "
        "keep this file valid, and only structural dependency changes require regenerating it "
        "with `python3 scripts/oss/third-party-notices.py`. CI verifies the committed copy with "
        "the same script in `--check` mode."
    )
    lines.append("")
    lines.append(
        "ArggonStores itself is licensed under GNU AGPL-3.0 or, alternatively, under the "
        "ArggonStores Commercial License; see `LICENSE`, `COMMERCIAL-LICENSE.md` and `NOTICE`."
    )
    lines.append("")
    if DECLARED_EXCLUSIONS:
        lines.append(
            "The following packages are deliberately not listed: none of their content is "
            "published into the images. Each one is declared with its reason in "
            "`scripts/oss/third-party-notices.py`, which fails when a restored package no longer "
            "matches its declaration. A development dependency is left out together with "
            "everything that only it brings in; the dependencies of the other excluded packages "
            "are still checked and listed when they ship."
        )
        lines.append("")
        for lowered, exclusion in sorted(DECLARED_EXCLUSIONS.items()):
            lines.append(f"- **{exclusion['id']}** — {exclusion['reason']}")
        lines.append("")
    for license_name in LICENSE_ORDER:
        entries = sorted(license_packages[license_name], key=lambda item: item[0].lower())
        if not entries:
            continue
        lines.append(f"## {license_name}")
        lines.append("")
        lines.append(LICENSE_TEXTS[license_name].rstrip())
        lines.append("")
        lines.append("Packages under this license:")
        lines.append("")
        for package_id, info, extra in entries:
            shipped = shipped_notes.get(package_id.lower())
            copyright_line = info["copyright"]
            if extra is not None:
                lines.append(
                    f"- **{package_id}** — license resolved from the repository: {extra['source']} "
                    f"({extra['reason']})"
                )
            elif shipped and copyright_line:
                lines.append(f"- **{package_id}** — {copyright_line} ({shipped})")
            elif copyright_line:
                lines.append(f"- **{package_id}** — {copyright_line}")
            elif shipped:
                lines.append(f"- **{package_id}** ({shipped})")
            else:
                lines.append(f"- **{package_id}**")
        lines.append("")
    base_lines = []
    for reference in sorted(base_keys):
        entry = BASE_IMAGES[reference]
        if entry["ships"]:
            base_lines.append(
                f"| {entry['component']} ({reference}) | {entry['license']} | {entry['ships_in']} "
                f"| {entry['source']} |"
            )
    for program in sorted(program_keys):
        entry = BUNDLED_PROGRAMS[program]
        base_lines.append(
            f"| {entry['component']} | {entry['license']} | {entry['ships_in']} | {entry['source']} |"
        )
    for entry in runtime_rows:
        base_lines.append(
            f"| {entry['component']} | {entry['license']} | {entry['ships_in']} | {entry['source']} |"
        )
    if base_lines:
        lines.append("## Base images and bundled programs")
        lines.append("")
        lines.append(
            "The published images are built on top of, and ship together with, the following "
            "components; each keeps its own license. The build stages of the Dockerfiles are "
            "declared in the generator but nothing from them ships."
        )
        lines.append("")
        lines.append("| Component | License | Ships in | Source |")
        lines.append("| --- | --- | --- | --- |")
        lines.extend(base_lines)
        lines.append("")
        lines.append(
            "BusyBox is a separate, unmodified program inside the api image (mere aggregation): "
            "its GPL-2.0-only license covers BusyBox itself and does not extend to ArggonStores."
        )
        lines.append("")
        if runtime_pack["paths"]:
            lines.append(
                "The .NET runtime pack bundles third-party components of its own. Their notices are "
                "not reproduced here: each image that ships the pack carries an exact copy of its "
                "`THIRD-PARTY-NOTICES.TXT`, outside the web root, taken from the pack that the Docker "
                "build restores. CI checks the SHA-256 of each copy against the file of the pack "
                "restored by the same SDK. The SDK bands in use restore different runtime versions of "
                "the pack, so the copy lists the notices of the runtime version its image was built with."
            )
            lines.append("")
            for ships_in, path in runtime_pack["paths"]:
                lines.append(f"- {ships_in}: `{path}`")
            lines.append("")
            lines.append(
                f"The generator pins every notice of the pack in `{RUNTIME_PACK_PIN_PATH.relative_to(ROOT)}` "
                "and fails when a notice appears, disappears or changes its text. The notices of the "
                "pack, with the license identifier read from each, are:"
            )
            lines.append("")
            lines.append("| Notice | License |")
            lines.append("| --- | --- |")
            for name, licenses in sorted(
                runtime_pack["components"], key=lambda component: component[0].lower()
            ):
                lines.append(f"| {name} | {', '.join(licenses)} |")
            lines.append("")
        lines.append(
            "The base images also contain a Linux distribution userland (Ubuntu, Debian or "
            "Alpine); those distributions ship their own package sets under their own licenses, "
            "as documented by each distribution."
        )
        lines.append("")
    if questpdf_entries:
        lines.append(QUESTPDF_SECTION.rstrip())
        lines.append("")
        for package_id, info in questpdf_entries:
            copyright_line = info["copyright"]
            if copyright_line:
                lines.append(f"{package_id} — {copyright_line}")
            else:
                lines.append(package_id)
        lines.append("")
        lines.append(
            "The QuestPDF package additionally bundles native dependencies (Skia, HarfBuzz, "
            "libpng, libjpeg-turbo, expat, zlib, libwebp, wuffs, libgrapheme, qpdf) whose "
            "licenses are shipped inside the package under `ExternalDependencyLicenses/`."
        )
        lines.append("")
    lines.append("## Frontend assets")
    lines.append("")
    lines.append(
        "The web image bundles the following assets with the web application. For each one the "
        "license file, or the file that carries the notice, is in this repository and is "
        "published with it."
    )
    lines.append("")
    for name, license_name, reference in FRONTEND_ASSETS:
        lines.append(f"- **{name}** — {license_name} — {reference}")
    lines.append("")
    return "\n".join(lines) + "\n"


def normalize(text):
    return text.replace("\r\n", "\n")


def main(argv=None):
    argv = list(sys.argv[1:] if argv is None else argv)
    check = False
    refresh = False
    for arg in argv:
        if arg == "--check":
            check = True
        elif arg == "--refresh-runtime-pack":
            refresh = True
        else:
            print(f"unknown argument: {arg}", file=sys.stderr)
            return 2
    if check and refresh:
        print("third-party-notices: --check and --refresh-runtime-pack exclude each other", file=sys.stderr)
        return 2
    try:
        packages, shipped_notes, seen_exclusions, graphs = build_inventory()
        base_keys, program_keys = verify_base_components()
        runtime_rows = verify_runtime_components(graphs)
        runtime_pack = verify_runtime_pack(graphs, refresh)
        content = render(
            packages, shipped_notes, base_keys, program_keys, runtime_rows, runtime_pack
        )
    except NoticeError as error:
        print(f"third-party-notices: {error}", file=sys.stderr)
        return 1
    if check:
        if not OUTPUT_PATH.is_file():
            print(f"third-party-notices: {OUTPUT_NAME} is missing; run the generator without --check", file=sys.stderr)
            return 1
        committed = normalize(OUTPUT_PATH.read_text(encoding="utf-8"))
        if committed != content:
            diff = difflib.unified_diff(
                committed.splitlines(),
                content.splitlines(),
                fromfile="committed " + OUTPUT_NAME,
                tofile="generated " + OUTPUT_NAME,
                lineterm="",
            )
            print(f"third-party-notices: {OUTPUT_NAME} is out of date; run 'python3 scripts/oss/third-party-notices.py' to regenerate", file=sys.stderr)
            print("\n".join(list(diff)[:40]), file=sys.stderr)
            return 1
        print(f"third-party-notices: {OUTPUT_NAME} is up to date")
        return 0
    OUTPUT_PATH.write_text(content, encoding="utf-8", newline="\n")
    total = sum(len(occurrences) for occurrences in packages.values())
    print(f"third-party-notices: wrote {OUTPUT_NAME} ({len(packages)} packages, {total} resolved versions)")
    unseen = sorted(DECLARED_EXCLUSIONS[name]["id"] for name in set(DECLARED_EXCLUSIONS) - seen_exclusions)
    if unseen:
        print(
            "third-party-notices: declared exclusions that the restored graph of this SDK does not "
            "contain (kept on purpose, other SDK bands restore them): " + ", ".join(unseen),
            file=sys.stderr,
        )
    return 0


if __name__ == "__main__":
    sys.exit(main())
