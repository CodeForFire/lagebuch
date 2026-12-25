# Common development tasks. Run `make` (or `make help`) for the target list.
#
# These targets only wrap the commands already documented in README.md,
# CONTRIBUTING.md, docker/README.md and .github/workflows/ — nothing here is a
# build system of its own, and CI deliberately does not call it.
#
# The Android head is built in Docker, never on the host: Microsoft.Android.Sdk
# rejects any JDK above 21 (error XA0030) and current distros ship newer ones.
# Everything after the build — emulator, install, logcat — uses the host
# Android SDK, because the build image has no emulator. `build` and `test`
# therefore run against LageBuch.Desktop.slnf, the solution minus that head;
# use `build-all` / `test-all` on a machine with a JDK <= 21.

DOTNET       ?= dotnet
CONFIG       ?= Debug
SLN          := LageBuch.sln
SLNF         := LageBuch.Desktop.slnf
APP          := src/LageBuch.App/LageBuch.App.csproj
ANDROID_PROJ := src/LageBuch.App.Android/LageBuch.App.Android.csproj
APP_ID       := de.codeforfire.lagebuch.app
FILTER       ?=
PROJECT      ?=
VERSION      ?= 0.1.0

# Google Play upload key. Outside the work tree on purpose — signing material is never
# committed, and $(DOCKER_HOME) is a build cache that gets wiped. See docs/releasing.md.
KEYSTORE      ?= $(HOME)/.config/lagebuch/lagebuch-upload.p12
KEYSTORE_PASS ?= $(HOME)/.config/lagebuch/lagebuch-upload.pass
KEY_ALIAS     ?= lagebuch-upload
# Derived from VERSION by scripts/android-version-code.sh, which the release workflow uses too.
# Set it only to override that; Google Play burns a versionCode permanently on first upload, so
# a number typed by hand is a mistake that cannot be taken back.
CODE          ?=

ANDROID_HOME ?= $(HOME)/Android/Sdk
ADB          := $(ANDROID_HOME)/platform-tools/adb
EMULATOR_BIN := $(ANDROID_HOME)/emulator/emulator
# The android CLI's `emulator create` names the AVD after its --profile, so
# this is both the AVD instance name and the device profile to create it
# with (`android emulator create --list-profiles` shows the full set).
AVD          ?= medium_tablet
# The phone profile the layout contract is written against: Medium_Phone_API_35 is 1080px @
# 420dpi = 411dp, the width CommandBarReachabilityTests and PhoneLayoutTests pin. `make
# emulator-phone` boots this one instead, because AVD defaults to the tablet and a tablet never
# shows the phone layout.
PHONE_AVD    ?= medium_phone
IMAGE        ?= lagebuch-android-build
DOCKER_HOME  ?= $(HOME)/.cache/lagebuch-android-build
APK          := src/LageBuch.App.Android/bin/$(CONFIG)/net10.0-android/$(APP_ID)-Signed.apk
# `aab` always builds Release, whatever CONFIG says — a debug bundle is not uploadable.
AAB          := src/LageBuch.App.Android/bin/Release/net10.0-android/$(APP_ID)-Signed.aab
RELEASE_APK  := src/LageBuch.App.Android/bin/Release/net10.0-android/$(APP_ID)-Signed.apk

# Matches .github/workflows/release.yml's PUBLISH_FLAGS.
PUBLISH_FLAGS := -c Release --self-contained true -p:PublishSingleFile=true \
                 -p:IncludeNativeLibrariesForSelfExtract=true \
                 -p:DebugType=none -p:DebugSymbols=false

# xunit.v3 launches each test assembly as its own apphost, which fails with
# "You must install .NET to run this application" unless DOTNET_ROOT points at
# the runtime — not the case when the SDK lives outside the system prefix
# (~/.dotnet). Derive it from the dotnet actually on PATH; an existing
# DOTNET_ROOT in the environment wins.
export DOTNET_ROOT ?= $(patsubst %/,%,$(dir $(realpath $(shell command -v $(DOTNET)))))

# FILTER reaches the recipe as an environment variable and is expanded by the
# shell, never pasted into the command text, so `|`, `&` and embedded quotes
# (FILTER='DisplayName~"Hauptstr. 12"') all reach dotnet test as one argument.
# $(value) takes FILTER as typed, before make would expand a `$5` inside it,
# and := stores that text without expanding it again on export.
export LAGEBUCH_TEST_FILTER := $(value FILTER)
TEST_FILTER := $${LAGEBUCH_TEST_FILTER:+--filter "$$LAGEBUCH_TEST_FILTER"}
# A FILTER that matches nothing runs no tests and currently still exits 0, so
# narrow with PROJECT=tests/LageBuch.Domain.Tests and check for "Passed!".
# The xunit adapters have no Name property, so Name~ matches nothing; use
# FullyQualifiedName~ for a class or a method (docs/testing.md).
TEST_TARGET := $(if $(PROJECT),$(PROJECT),$(SLNF))

.DEFAULT_GOAL := help

.PHONY: help restore build build-all test test-all mutate run format format-check codeql ci clean \
        android-image android-image-rebuild apk aab emulator install run-android \
        logcat uninstall package-linux logo-assets samples screenshots demo-gif \
        play-listing-check play-screenshots phone-screenshots emulator-phone osm-streets

help: ## Show this help
	@awk 'BEGIN {FS = ":.*## "} \
	     /^[a-zA-Z0-9_-]+:.*## / {printf "  \033[36m%-22s\033[0m %s\n", $$1, $$2} \
	     /^## / {printf "\n%s\n", substr($$0, 4)}' $(MAKEFILE_LIST)
	@echo ""
	@echo "  Variables: CONFIG=$(CONFIG) AVD=$(AVD) FILTER= PROJECT= VERSION=$(VERSION)"
	@echo "             ANDROID_HOME=$(ANDROID_HOME)"

## .NET (host)

restore: ## Restore NuGet packages
	$(DOTNET) restore $(SLNF)

build: ## Build everything except the Android head
	$(DOTNET) build $(SLNF) -c $(CONFIG)

build-all: ## Build the full solution incl. Android (needs JDK <= 21)
	$(DOTNET) build $(SLN) -c $(CONFIG)

test: ## Run tests (PROJECT=path and/or FILTER=FullyQualifiedName~Foo to narrow)
	$(DOTNET) test $(TEST_TARGET) -c $(CONFIG) $(TEST_FILTER)

test-all: ## Run tests over the full solution (needs JDK <= 21)
	$(DOTNET) test $(SLN) -c $(CONFIG) $(TEST_FILTER)

# Projects with a tests/LageBuch.<name>.Tests/stryker-config.json. Sync.Hosting
# and the Avalonia projects are left out: their tests open real sockets or run
# headless UI, which is too slow and too flaky to repeat once per mutant.
MUTATE_PROJECTS := Domain Sync Documents Persistence AppLogic Osm

# SINCE=<committish> is the pull request gate in .github/workflows/mutation.yml
# (SINCE=origin/main): it mutates only the lines of .cs files changed since the
# merge base, working tree included, passed to --mutate as character spans,
# then scores those mutants and fails below BREAK. Stryker's own --since is not
# used: it mutates and scores whole files, and inside a git worktree it finds no
# changes at all.
#
# Without SINCE, the whole project is mutated and fails below the floor in its
# stryker-config.json (thresholds.break). That floor guards the weekly run; the
# SINCE run overrides it with --break-at 0, since the floor is a project score
# and would otherwise judge the changed files as a whole again.
SINCE ?=
BREAK ?= 80
MUTATE_OUT = $(CURDIR)/StrykerOutput/$(PROJECT)
MUTATE_SCORE = python3 -I scripts/mutation-diff-score.py

mutate: ## Mutation-test one project (PROJECT=Domain|Sync|Documents|Persistence|AppLogic|Osm [SINCE= BREAK=80])
	@if [ -z "$(filter $(PROJECT),$(MUTATE_PROJECTS))" ]; then \
	  echo "Usage: make mutate PROJECT=<one of: $(MUTATE_PROJECTS)>"; exit 2; fi
	@rm -f $(MUTATE_OUT)/reports/changed-lines.md
	@if [ -z "$(SINCE)" ]; then \
	  (cd tests/LageBuch.$(PROJECT).Tests && $(DOTNET) tool run dotnet-stryker --output $(MUTATE_OUT)) || exit $$?; \
	  echo "Report: $(MUTATE_OUT)/reports/mutation-report.html"; \
	else \
	  patterns=$$($(MUTATE_SCORE) patterns --base "$(SINCE)" --project-dir src/LageBuch.$(PROJECT)) || exit 2; \
	  if [ -z "$$patterns" ]; then \
	    echo "No line in LageBuch.$(PROJECT) added or changed since $(SINCE) -- nothing to mutate."; exit 0; fi; \
	  set --; for p in $$patterns; do set -- "$$@" --mutate "**/$$p"; done; \
	  (cd tests/LageBuch.$(PROJECT).Tests && $(DOTNET) tool run dotnet-stryker --output $(MUTATE_OUT) --break-at 0 "$$@") || exit $$?; \
	  echo "Report: $(MUTATE_OUT)/reports/mutation-report.html"; \
	  $(MUTATE_SCORE) score --report $(MUTATE_OUT)/reports/mutation-report.json --base "$(SINCE)" \
	    --project-dir src/LageBuch.$(PROJECT) --threshold $(BREAK) --summary $(MUTATE_OUT)/reports/changed-lines.md; \
	fi

run: ## Run the desktop app
	$(DOTNET) run --project $(APP)

# whitespace+style only: the analyzer pass is already a build gate here
# (AnalysisMode=All + TreatWarningsAsErrors), and `dotnet format analyzers`
# evaluates test projects differently from the build, reporting CA1515 on
# every public test class.
format: ## Apply dotnet format (whitespace + style)
	$(DOTNET) format whitespace $(SLNF)
	$(DOTNET) format style $(SLNF)

format-check: ## Fail if dotnet format would change anything
	$(DOTNET) format whitespace $(SLNF) --verify-no-changes
	$(DOTNET) format style $(SLNF) --verify-no-changes

BASE ?= origin/main

codeql: ## Run the PR's CodeQL analysis locally; fail on a result in lines changed since BASE (origin/main)
	scripts/codeql-local.sh "$(BASE)"

ci: ## Reproduce the CI build+test legs locally (desktop projects only — excludes the Android head)
	$(DOTNET) restore $(SLNF)
	$(DOTNET) build $(SLNF) --configuration Release --no-restore
	$(DOTNET) test $(SLNF) --configuration Release --no-build --verbosity normal

clean: ## Remove build output (bin/ and obj/)
	-$(DOTNET) clean $(SLNF)
	find src tests -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +

# AGS=<amtlicher Gemeindeschlüssel> (or RELATION=<OSM id>) picks the Gemeinde. OUT=<file>
# writes the districts/streets fragment there instead of stdout; MERGE=<file> replaces the
# Ortsteile and Straßen inside an exported Stammdaten file in place. See docs/master-data.md.
AGS      ?=
RELATION ?=
OUT      ?=
MERGE    ?=
OSM_ARGS  = $(if $(AGS),--ags $(AGS)) $(if $(RELATION),--relation $(RELATION)) \
            $(if $(OUT),--out $(OUT)) $(if $(MERGE),--merge $(MERGE))

osm-streets: ## Straßen and Ortsteile from OpenStreetMap (AGS=09179121 [OUT=file | MERGE=stammdaten.json])
	$(DOTNET) run --project tools/LageBuch.OsmImport -c $(CONFIG) -- $(OSM_ARGS)

## Android (built in Docker, run on the host)

android-image: ## Build the Android build image if it is missing
	@docker image inspect $(IMAGE) >/dev/null 2>&1 \
	  || docker build -f docker/android-build.Dockerfile -t $(IMAGE) docker/

android-image-rebuild: ## Rebuild the Android build image unconditionally
	docker build -f docker/android-build.Dockerfile -t $(IMAGE) docker/

# -u keeps bin/ and obj/ owned by the host user — a root-owned build tree breaks
# the next host `make build`, and only root can clear it again. That needs a
# writable HOME, which $(DOCKER_HOME) provides: a Docker named volume would be
# root-owned and unwritable, and a throwaway HOME would regenerate the Android
# debug keystore on every run, so each APK would be signed with a different key
# and `adb install -r` would reject the update. The host NuGet cache is mounted
# inside it so packages carry over from host builds.
apk: android-image ## Build an installable APK in Docker
	@mkdir -p "$(DOCKER_HOME)"
	docker run --rm \
	  -u $$(id -u):$$(id -g) \
	  -e HOME=/home/build -e DOTNET_CLI_HOME=/home/build \
	  -e DOTNET_NOLOGO=1 -e DOTNET_CLI_TELEMETRY_OPTOUT=1 \
	  -v "$(DOCKER_HOME)":/home/build \
	  -v "$$HOME/.nuget":/home/build/.nuget \
	  -v "$$PWD":/src $(IMAGE) \
	  publish $(ANDROID_PROJ) -c $(CONFIG) -f net10.0-android \
	  -p:AndroidPackageFormat=apk -p:EmbedAssembliesIntoApk=true
	@echo "APK: $(APK)"

# The release bundle for Google Play. Unlike `apk` this one is signed with the real upload key,
# so it needs the keystore mounted in — read-only, and as its own mount, because it deliberately
# lives outside both the work tree and $(DOCKER_HOME). The password is passed as file:, never as
# a literal: an -p:AndroidSigningStorePass=<secret> would land in the MSBuild binlog and in `ps`,
# and the env: form is documented as unsupported when the package format is aab.
#
# One publish emits both files: the .aab, and the universal .apk that bundletool extracts from
# that same signed bundle. The .apk is therefore worth installing as a check on the bundle.
aab: android-image ## Build the signed .aab for Google Play (VERSION=x.y.z)
	@test -f "$(KEYSTORE)" \
	  || { echo "No upload keystore at $(KEYSTORE) — see docs/releasing.md, 'Google Play'."; exit 1; }
	@test -f "$(KEYSTORE_PASS)" \
	  || { echo "No keystore password file at $(KEYSTORE_PASS) — see docs/releasing.md."; exit 1; }
	@mkdir -p "$(DOCKER_HOME)"
	@code="$(CODE)"; \
	  if [ -z "$$code" ]; then code=$$(scripts/android-version-code.sh "$(VERSION)") || exit 1; fi; \
	  echo "versionCode $$code   ($(VERSION))"; \
	  docker run --rm \
	    -u $$(id -u):$$(id -g) \
	    -e HOME=/home/build -e DOTNET_CLI_HOME=/home/build \
	    -e DOTNET_NOLOGO=1 -e DOTNET_CLI_TELEMETRY_OPTOUT=1 \
	    -v "$(DOCKER_HOME)":/home/build \
	    -v "$$HOME/.nuget":/home/build/.nuget \
	    -v "$$PWD":/src \
	    -v "$(dir $(KEYSTORE))":/keys:ro \
	    $(IMAGE) \
	    publish $(ANDROID_PROJ) -c Release -f net10.0-android \
	    -p:EmbedAssembliesIntoApk=true \
	    -p:ApplicationVersion=$$code \
	    -p:ApplicationDisplayVersion=$(VERSION) -p:Version=$(VERSION) \
	    -p:AndroidSigningKeyStore=/keys/$(notdir $(KEYSTORE)) \
	    -p:AndroidSigningKeyAlias=$(KEY_ALIAS) \
	    -p:AndroidSigningStorePass=file:/keys/$(notdir $(KEYSTORE_PASS)) \
	    -p:AndroidSigningKeyPass=file:/keys/$(notdir $(KEYSTORE_PASS))
	@echo "AAB: $(AAB)"
	@echo "APK: $(RELEASE_APK)   (universal, extracted from that bundle)"

emulator-phone: ## Boot the phone emulator (PHONE_AVD=name) — the layout AVD defaults to a tablet
	$(MAKE) emulator AVD=$(PHONE_AVD)

emulator: ## Boot the emulator (AVD=name) and wait for it
	@test -x "$(EMULATOR_BIN)" \
	  || { echo "No emulator at $(EMULATOR_BIN) — set ANDROID_HOME=/path/to/sdk"; exit 1; }
	@if $(ADB) devices | grep -q "device$$"; then \
	  echo "A device is already attached — skipping launch."; \
	else \
	  "$(EMULATOR_BIN)" -list-avds | grep -qx "$(AVD)" || { \
	    echo "AVD '$(AVD)' not found. Available: $$("$(EMULATOR_BIN)" -list-avds | tr '\n' ' ')"; \
	    echo "Create one with:"; \
	    echo "  $(ANDROID_HOME)/cmdline-tools/latest/bin/android sdk install system-images/android-36/google_apis/x86_64"; \
	    echo "  $(ANDROID_HOME)/cmdline-tools/latest/bin/android emulator create --profile=$(AVD)"; \
	    echo "  ('android emulator create --list-profiles' shows other device profiles)"; \
	    exit 1; \
	  }; \
	  echo "Booting $(AVD)..."; \
	  "$(EMULATOR_BIN)" -avd $(AVD) >/dev/null 2>&1 & \
	  $(ADB) wait-for-device; \
	  until [ "$$($(ADB) shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = "1" ]; do sleep 2; done; \
	  echo "$(AVD) booted."; \
	fi

install: apk ## Install the APK on the attached device/emulator
	@$(ADB) install -r $(APK) || { \
	  echo "If this failed with INSTALL_FAILED_UPDATE_INCOMPATIBLE, the installed"; \
	  echo "copy was signed with a different debug key — run 'make uninstall' first."; \
	  exit 1; \
	}

# `monkey` with the launcher category rather than `am start -n .../MainActivity`:
# Avalonia.Android generates a CRC-prefixed activity name that is not stable.
run-android: emulator install ## Boot the emulator, install and launch the app
	$(ADB) shell monkey -p $(APP_ID) -c android.intent.category.LAUNCHER 1

logcat: ## Follow logcat for the running app
	@pid=$$($(ADB) shell pidof -s $(APP_ID) 2>/dev/null | tr -d '\r'); \
	if [ -z "$$pid" ]; then \
	  echo "$(APP_ID) is not running — start it with 'make run-android'."; exit 1; \
	fi; \
	$(ADB) logcat --pid=$$pid

uninstall: ## Remove the app from the attached device/emulator
	$(ADB) uninstall $(APP_ID)

## Packaging

package-linux: ## Build a local .deb (VERSION=x.y.z)
	$(DOTNET) publish $(APP) -r linux-x64 $(PUBLISH_FLAGS) -p:Version=$(VERSION) -o publish
	packaging/linux/build-deb.sh "$(VERSION)" publish \
	  src/LageBuch.App/Assets/icon.svg \
	  src/LageBuch.App/Assets/icon-small.svg \
	  src/LageBuch.App/Assets/document-1024.png dist

play-listing-check: ## Check the Play Store listing text against the Console's limits
	packaging/play/check-listing.sh

# Google Play rejects a store screenshot that is not exactly 16:9 or 9:16, which is why these
# are not the README's 1920x1032 images reused: those are 1.86:1. Same harness, same fictional
# Einsatz, 1080 rows instead of 1032.
play-screenshots: ## Regenerate docs/play/screenshots/*.png at 16:9 for the Play listing
	RENDER_OUT=$(CURDIR)/docs/play/screenshots RENDER_WIDTH=1920 RENDER_HEIGHT=1080 \
	  $(DOTNET) test tests/LageBuch.Acceptance.Tests -c $(CONFIG) \
	  --filter FullyQualifiedName~DemoFlowRenderTests

# Writes outside docs/ on purpose: these are for a pull request's before/after pair, not for the
# repository. docs/screenshots is the desktop set the README shows and must stay at 1920x1032.
phone-screenshots: ## Render the phone layout to out/phone-screenshots (412x915, for a PR)
	RENDER_OUT=$(CURDIR)/out/phone-screenshots RENDER_WIDTH=412 RENDER_HEIGHT=915 \
	  $(DOTNET) test tests/LageBuch.Acceptance.Tests -c $(CONFIG) \
	  --filter FullyQualifiedName~DemoFlowRenderTests

logo-assets: ## Regenerate the document icon, social preview and Play banner (needs ImageMagick, rsvg-convert)
	packaging/logo/build-logo-assets.sh

## Docs (README samples, screenshots, demo GIF)

samples: ## Regenerate docs/samples/uebung.lagebuch (DemoIncidentTests with SAMPLES_OUT)
	SAMPLES_OUT=$(CURDIR)/docs/samples $(DOTNET) test tests/LageBuch.Persistence.Tests -c $(CONFIG) \
	  --filter FullyQualifiedName~DemoIncidentTests

screenshots: ## Regenerate docs/screenshots/*.png (DemoFlowRenderTests with RENDER_OUT)
	RENDER_OUT=$(CURDIR)/docs/screenshots $(DOTNET) test tests/LageBuch.Acceptance.Tests -c $(CONFIG) \
	  --filter FullyQualifiedName~DemoFlowRenderTests

demo-gif: ## Build docs/demo/einsatz-flow.gif from docs/screenshots (needs ImageMagick + ffmpeg)
	packaging/demo/build-demo-gif.sh docs/screenshots docs/demo/einsatz-flow.gif
