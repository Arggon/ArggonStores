#!/usr/bin/env python3
"""Generate THIRD-PARTY-NOTICES.md for the ArggonStores container images.

The generator is deterministic and dependency free (Python 3 standard library
only). It discovers the .NET projects that are built into the images published
by ``.github/workflows/release.yml`` (by reading the Dockerfiles the workflow
references and collecting the ``.csproj`` files they copy), reads each
project's ``obj/project.assets.json`` produced by ``dotnet restore``, walks the
direct and transitive dependencies of the target framework and resolves one
license per package from the nuspec stored in the local NuGet cache.

License resolution order per package:
  1. ``<license type="expression">`` in the nuspec; the expression must be one
     of the canonical open-source licenses carried by this script.
  2. ``<license type="file">`` in the nuspec; only packages listed in
     ``CUSTOM_FILE_LICENSES`` are accepted (QuestPDF today) and they get their
     own section instead of a canonical license text.
  3. No license node, or only ``<licenseUrl>``: the package must appear in
     ``REPOSITORY_EXCEPTIONS`` with the license and the verified source.

A package without a ``lib`` folder only enters the list when it is declared in
``SHIPPED_CONTENT_PACKAGES`` with the content that the published images carry
(verified by publishing the web image); every other excluded dependency is
enumerated by name and reason in the generated file. The ``FROM`` lines of the
published Dockerfiles and the programs installed with ``apt-get`` are checked
against the ``BASE_IMAGES`` and ``BUNDLED_PROGRAMS`` tables, so an undeclared
base image or program makes the generator fail until its license is verified
and recorded.
Anything else makes the script fail with a clear message. Expressions that are
copyleft or otherwise incompatible with AGPL-3.0 also make the script fail
unless they are listed as an exception, which keeps the distribution of the
container images compatible with the AGPL-3.0 licensing of ArggonStores.

Package names are written without versions on purpose so Dependabot version
bumps do not invalidate the file; only structural dependency changes require
regenerating it. The script never embeds timestamps so two runs over the same
tree produce byte-identical output. Run ``python3
scripts/oss/third-party-notices.py`` to (re)write the file and
``python3 scripts/oss/third-party-notices.py --check`` to verify a committed
copy without touching it.
"""
import glob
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
        "source": "https://github.com/error-or/error-or (LICENSE)",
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

VERIFIED_ABSENT_PACKAGES = {
    "microsoft.dotnet.hotreload.webassembly.browser": (
        "browser hot-reload shim with runtime output that is never copied into the published "
        "wwwroot/_framework of the web image (verified against a publish of the project)"
    ),
}

SHIPPED_CONTENT_PACKAGES = {
    "microsoft.aspnetcore.app.internal.assets": "ships blazor.webassembly.js into wwwroot/_framework of the web image",
    "microsoft.net.sdk.webassembly.pack": "provides the build targets and the Wasm web.config template the web image publishes as its web.config",
}

FRONTEND_ASSETS = [
    (
        "Tailwind CSS (v4, via @tailwindcss/cli)",
        "MIT",
        "src/blazor/ArggonStores.Web/package.json",
    ),
    (
        "Manrope font (manrope-latin.woff2, manrope-latin-ext.woff2)",
        "SIL Open Font License 1.1",
        "src/blazor/ArggonStores.Web/wwwroot/fonts/LICENSE-manrope.txt",
    ),
    (
        "Inter font (inter-latin.woff2, inter-latin-ext.woff2)",
        "SIL Open Font License 1.1",
        "src/blazor/ArggonStores.Web/wwwroot/fonts/LICENSE-inter.txt",
    ),
    (
        "Material Symbols font (material-symbols-outlined.woff2)",
        "Apache-2.0",
        "src/blazor/ArggonStores.Web/wwwroot/fonts/LICENSE-material-symbols.txt",
    ),
]

BASE_IMAGES = {
    "mcr.microsoft.com/dotnet/sdk": {
        "component": ".NET SDK",
        "license": "MIT",
        "source": "https://github.com/dotnet/sdk/blob/main/LICENSE.txt",
        "ships": False,
        "role": "build stage of the api, web and db-scripts images; nothing of it ships",
    },
    "node": {
        "component": "Node.js (node:25-alpine image)",
        "license": "MIT",
        "source": "https://github.com/nodejs/node/blob/main/LICENSE",
        "ships": False,
        "role": "build stage that compiles the Tailwind CSS of the web image; nothing of it ships",
    },
    "mcr.microsoft.com/dotnet/aspnet": {
        "component": ".NET and ASP.NET Core runtime (aspnet:10.0-noble-chiseled-extra)",
        "license": "MIT",
        "source": "https://github.com/dotnet/aspnetcore/blob/main/LICENSE.txt and https://github.com/dotnet/runtime/blob/main/LICENSE.txt",
        "ships": True,
        "ships_in": "the api and db-scripts images",
        "role": "base image of the api and db-scripts runtime stages",
    },
    "nginx": {
        "component": "nginx (nginx:1.31-alpine)",
        "license": "BSD-2-Clause",
        "source": "https://nginx.org/LICENSE and https://github.com/nginx/nginx/blob/master/LICENSE",
        "ships": True,
        "ships_in": "the web image",
        "role": "base image of the web runtime stage",
    },
    "busybox": {
        "component": "BusyBox (busybox:musl image)",
        "license": "GPL-2.0-only",
        "source": "https://www.busybox.net/license.html",
        "ships": True,
        "ships_in": "the api image (/usr/bin/busybox, the healthcheck binary)",
        "role": "provides the healthcheck binary copied into the api image",
    },
    "postgres": {
        "component": "PostgreSQL (postgres:16-bookworm)",
        "license": "PostgreSQL License",
        "source": "https://www.postgresql.org/about/licence/",
        "ships": True,
        "ships_in": "the backup image",
        "role": "base image of the backup tooling",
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


def read_nuspec(package_id, version):
    base = NUGET_CACHE / package_id.lower() / version
    if not base.is_dir():
        candidates = sorted(glob.glob(str(NUGET_CACHE / package_id.lower() / "*")))
        candidates = [c for c in candidates if Path(c).is_dir()]
        if not candidates:
            return None
        base = Path(candidates[-1])
    direct = base / f"{package_id}.nuspec"
    lowered = base / f"{package_id.lower()}.nuspec"
    if direct.is_file():
        return ET.parse(direct).getroot()
    if lowered.is_file():
        return ET.parse(lowered).getroot()
    matches = sorted(glob.glob(str(base / "*.nuspec")))
    if matches:
        return ET.parse(matches[0]).getroot()
    return None


def package_has_runtime_lib(package_id, version):
    base = NUGET_CACHE / package_id.lower() / version
    if not base.is_dir():
        candidates = [c for c in sorted(glob.glob(str(NUGET_CACHE / package_id.lower() / "*"))) if Path(c).is_dir()]
        if not candidates:
            return True
        base = Path(candidates[-1])
    return (base / "lib").is_dir()


def nuspec_info(package_id, version):
    root = read_nuspec(package_id, version)
    license_expression = None
    license_file = None
    license_url = None
    copyright_line = None
    development_dependency = False
    if root is None:
        return {
            "expression": None,
            "file": None,
            "url": None,
            "copyright": None,
            "development": False,
            "missing": True,
        }
    for element in nuspec_elements(root, "license"):
        kind = element.get("type")
        text = (element.text or "").strip()
        if kind == "expression":
            license_expression = text
        elif kind == "file":
            license_file = text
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
        "missing": False,
    }


def version_sort_key(version):
    parts = re.split(r"[.+-]", version)
    key = []
    for part in parts:
        if part.isdigit():
            key.append((1, int(part)))
        else:
            key.append((0, part))
    return key


def published_projects():
    dockerfiles = published_dockerfiles()
    projects = []
    for dockerfile in dockerfiles:
        path = ROOT / dockerfile
        if not path.is_file():
            raise NoticeError(f"dockerfile from release workflow not found: {dockerfile}")
        text = path.read_text(encoding="utf-8")
        for csproj in re.findall(r"[A-Za-z0-9_.\-/]+\.csproj", text):
            project_path = (path.parent / csproj).resolve()
            if not project_path.is_file():
                project_path = (ROOT / csproj).resolve()
            if not project_path.is_file():
                raise NoticeError(f"csproj referenced by {dockerfile} not found: {csproj}")
            entry = str(project_path.parent.relative_to(ROOT)).replace("\\", "/")
            if entry not in projects:
                projects.append(entry)
    if not projects:
        raise NoticeError("no .NET projects are published by the release workflow")
    return sorted(projects)


def load_dependency_graph(project_dir):
    assets_path = ROOT / project_dir / "obj" / "project.assets.json"
    if not assets_path.is_file():
        raise NoticeError(
            f"missing {assets_path.relative_to(ROOT)}; run 'dotnet restore ArggonStores.slnx' first"
        )
    assets = json.loads(assets_path.read_text(encoding="utf-8"))
    targets = assets.get("targets", {})
    framework = next((key for key in targets if "/" not in key and key.startswith("net")), None)
    if framework is None:
        raise NoticeError(f"no target framework group found in {assets_path.relative_to(ROOT)}")
    entries = targets[framework]
    direct = set()
    project_frameworks = assets.get("project", {}).get("frameworks", {}).get(framework, {})
    for package_id, spec in project_frameworks.get("dependencies", {}).items():
        if spec.get("target") == "Package":
            key = match_entry(entries, package_id)
            if key:
                direct.add(key)
            else:
                raise NoticeError(f"package {package_id} of {project_dir} is missing from the restore targets")
    return entries, direct


def match_entry(entries, package_id):
    lowered = package_id.lower() + "/"
    for key in entries:
        if key.lower().startswith(lowered):
            return key
    return None


def collect_packages(entries, roots):
    packages = {}
    excluded = {}
    shipped_notes = {}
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
        if info["missing"]:
            raise NoticeError(f"nuspec for {package_id} {version} not found in the NuGet cache ({NUGET_CACHE})")
        if info["development"]:
            excluded[lowered] = (package_id, "development dependency (design-time only, not shipped)")
            continue
        verified_absent = VERIFIED_ABSENT_PACKAGES.get(lowered)
        if verified_absent is not None:
            excluded[lowered] = (package_id, verified_absent)
            continue
        pending.extend(resolve_dependencies(entries, entry))
        if not package_has_runtime_lib(package_id, version):
            shipped = SHIPPED_CONTENT_PACKAGES.get(lowered)
            if shipped is None:
                excluded[lowered] = (
                    package_id,
                    "build-time only package (analyzers, tasks or dev middleware)",
                )
                continue
            packages[lowered] = (package_id, version, info)
            shipped_notes[lowered] = shipped
            continue
        packages[lowered] = (package_id, version, info)
    return packages, excluded, shipped_notes


def resolve_dependencies(entries, entry):
    resolved = []
    for dependency in entry.get("dependencies", {}):
        key = match_entry(entries, dependency)
        if key is None:
            raise NoticeError(f"dependency {dependency} was not restored into the target framework graph")
        resolved.append(key)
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
        license_path = NUGET_CACHE / lowered / version / custom["file"]
        if not license_path.is_file():
            candidates = sorted(glob.glob(str(NUGET_CACHE / lowered / "*")))
            license_path = None
            for candidate in candidates:
                path = Path(candidate) / custom["file"]
                if path.is_file():
                    license_path = path
                    break
            if license_path is None:
                raise NoticeError(f"license file {custom['file']} not found for {package_id} {version}")
        return custom, {"file": str(license_path)}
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
    excluded = {}
    shipped_notes = {}
    for project_dir in published_projects():
        entries, direct = load_dependency_graph(project_dir)
        project_packages, project_excluded, project_shipped = collect_packages(entries, direct)
        for lowered, value in project_packages.items():
            occurrences = packages.setdefault(lowered, [])
            if any(existing[0].lower() == value[0].lower() and existing[1] == value[1] for existing in occurrences):
                continue
            occurrences.append(value)
        excluded.update(project_excluded)
        shipped_notes.update(project_shipped)
    return packages, excluded, shipped_notes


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
        for line in dockerfile.read_text(encoding="utf-8").splitlines():
            if not line.startswith("FROM"):
                continue
            tokens = [token for token in line.split()[1:] if not token.startswith("--")]
            if not tokens:
                raise NoticeError(f"unparsable FROM line in {name}: {line}")
            images.append((name, tokens[0]))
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
        repository = image.split("@", 1)[0]
        if ":" in repository:
            head, tail = repository.rsplit(":", 1)
            if "/" not in tail:
                repository = head
        repository = repository.lower()
        if repository not in BASE_IMAGES:
            raise NoticeError(
                f"base image {image} used by {name} is not declared in the BASE_IMAGES table of "
                "scripts/oss/third-party-notices.py; verify its license and add it"
            )
        base_keys.add(repository)
    for name, program in parse_apt_programs(dockerfiles):
        if program not in BUNDLED_PROGRAMS:
            raise NoticeError(
                f"program {program} installed by {name} is not declared in the BUNDLED_PROGRAMS "
                "table of scripts/oss/third-party-notices.py; verify its license and add it"
            )
        program_keys.add(program)
    return base_keys, program_keys


def render(packages, excluded, shipped_notes, base_keys, program_keys):
    license_packages = {name: [] for name in LICENSE_ORDER}
    questpdf_entries = []
    exception_entries = []
    for lowered, occurrences in sorted(packages.items()):
        resolved = {}
        for package_id, version, info in occurrences:
            license_key, extra = resolve_license(package_id, version, info)
            is_custom_file = isinstance(license_key, dict)
            resolved.setdefault(
                "custom" if is_custom_file else license_key,
                (license_key, extra, package_id, version, info),
            )
            if len(resolved) > 1:
                names = ", ".join(sorted(resolved))
                raise NoticeError(f"{package_id} resolves to conflicting licenses across versions: {names}")
        license_key, extra, package_id, version, info = next(iter(resolved.values()))
        if isinstance(license_key, dict):
            questpdf_entries.append((package_id, version, info))
            continue
        license_packages[license_key].append((package_id, info, extra))
        if extra is not None:
            exception_entries.append((package_id, extra))

    lines = []
    lines.append("# Third-party notices")
    lines.append("")
    lines.append(
        "This file lists the third-party .NET packages that the ArggonStores container images "
        "(api, web and db-scripts) carry, grouped by license, plus the frontend assets bundled "
        "with the web image."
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
    if excluded:
        lines.append("Excluded from this list because nothing they carry is published into the images:")
        lines.append("")
        for lowered in sorted(excluded):
            package_id, reason = excluded[lowered]
            lines.append(f"- **{package_id}** — {reason}")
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
    for repository in sorted(base_keys):
        entry = BASE_IMAGES[repository]
        if not entry["ships"]:
            continue
        base_lines.append(
            f"| {entry['component']} | {entry['license']} | {entry['ships_in']} | {entry['source']} |"
        )
    for program in sorted(program_keys):
        entry = BUNDLED_PROGRAMS[program]
        base_lines.append(
            f"| {entry['component']} | {entry['license']} | {entry['ships_in']} | {entry['source']} |"
        )
    if "nginx" in base_keys:
        base_lines.append(
            "| Blazor WebAssembly runtime (dotnet.js and the boot files in wwwroot/_framework) | MIT | the web image | https://github.com/dotnet/runtime/blob/main/LICENSE.txt |"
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
        lines.append(
            "The base images also contain a Linux distribution userland (Ubuntu, Debian or "
            "Alpine); those distributions ship their own package sets under their own licenses, "
            "as documented by each distribution."
        )
        lines.append("")
    if questpdf_entries:
        lines.append(QUESTPDF_SECTION.rstrip())
        lines.append("")
        for package_id, version, info in questpdf_entries:
            copyright_line = info["copyright"]
            if copyright_line:
                lines.append(f"{package_id} {version} — {copyright_line}")
            else:
                lines.append(f"{package_id} {version}")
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
        "The web image bundles the following assets with the web application; the license files "
        "referenced below live in this repository and are distributed with it."
    )
    lines.append("")
    for name, license_name, reference in FRONTEND_ASSETS:
        lines.append(f"- **{name}** — {license_name} — `{reference}`")
    lines.append("")
    return "\n".join(lines) + "\n"


def normalize(text):
    return text.replace("\r\n", "\n")


def main(argv=None):
    argv = list(sys.argv[1:] if argv is None else argv)
    check = False
    for arg in argv:
        if arg == "--check":
            check = True
        else:
            print(f"unknown argument: {arg}", file=sys.stderr)
            return 2
    try:
        packages, excluded, shipped_notes = build_inventory()
        base_keys, program_keys = verify_base_components()
        content = render(packages, excluded, shipped_notes, base_keys, program_keys)
    except NoticeError as error:
        print(f"third-party-notices: {error}", file=sys.stderr)
        return 1
    if check:
        if not OUTPUT_PATH.is_file():
            print(f"third-party-notices: {OUTPUT_NAME} is missing; run the generator without --check", file=sys.stderr)
            return 1
        committed = normalize(OUTPUT_PATH.read_text(encoding="utf-8"))
        if committed != content:
            import difflib
            diff = list(
                difflib.unified_diff(
                    committed.splitlines(),
                    content.splitlines(),
                    fromfile="committed " + OUTPUT_NAME,
                    tofile="generated " + OUTPUT_NAME,
                    lineterm="",
                )
            )
            print(f"third-party-notices: {OUTPUT_NAME} is out of date; run 'python3 scripts/oss/third-party-notices.py' to regenerate", file=sys.stderr)
            print("\n".join(diff[:40]), file=sys.stderr)
            return 1
        print(f"third-party-notices: {OUTPUT_NAME} is up to date")
        return 0
    OUTPUT_PATH.write_text(content, encoding="utf-8", newline="\n")
    total = sum(len(occurrences) for occurrences in packages.values())
    names = len(packages)
    print(f"third-party-notices: wrote {OUTPUT_NAME} ({names} packages, {total} resolved versions)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
