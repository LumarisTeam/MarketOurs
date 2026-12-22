#!/usr/bin/env bash

# 在 macOS 上本地构建并发布 Apple 产物：
#   - 签名使用本机钥匙串里的证书 + Xcode 里登录的开发者账号（不依赖 CI 的 ASC API Key 权限）
#   - 构建完成后可选上传 App Store Connect（TestFlight），这一步仍需要 ASC API Key
#   - 不经过 Downloader 平台：App Store 签名的 ipa/pkg 无法被用户直接下载安装
#
# 用法：
#   scripts/release-apple.sh [ios|macos|all] [--upload] [--output-dir DIR]
#                            [--channel appstore] [--skip-clean] [--dry-run]
#
# --upload 需要：
#   ASC_API_KEY_ID    App Store Connect API Key ID
#   ASC_ISSUER_ID     Issuer ID
#   ASC_API_KEY_PATH  .p8 路径；不填时依次查找
#                     ~/.appstoreconnect/private_keys/AuthKey_<ID>.p8、~/keys/AuthKey_<ID>.p8

set -Eeuo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
CALLER_PWD="$(pwd)"

TARGETS=()
UPLOAD="false"
OUTPUT_DIR="dist"
OUTPUT_DIR_EXPLICIT="false"
CHANNEL="appstore"
SKIP_CLEAN="false"
DRY_RUN="false"

log() { printf '[apple] %s\n' "$*"; }
die() { printf '[apple] ERROR: %s\n' "$*" >&2; exit 1; }

# --upload 的凭证在构建前就检查：否则构建跑完才因为缺环境变量退出。
require_upload_credentials() {
  [[ -n "${ASC_API_KEY_ID:-}" ]] || die "--upload requires ASC_API_KEY_ID"
  [[ -n "${ASC_ISSUER_ID:-}" ]] || die "--upload requires ASC_ISSUER_ID"
  if [[ -z "${ASC_API_KEY_PATH:-}" ]]; then
    for candidate in \
      "${HOME}/.appstoreconnect/private_keys/AuthKey_${ASC_API_KEY_ID}.p8" \
      "${HOME}/keys/AuthKey_${ASC_API_KEY_ID}.p8"; do
      if [[ -f "${candidate}" ]]; then ASC_API_KEY_PATH="${candidate}"; break; fi
    done
  fi
  [[ -n "${ASC_API_KEY_PATH:-}" && -f "${ASC_API_KEY_PATH}" ]] ||
    die "--upload requires ASC_API_KEY_PATH (or put the .p8 in ~/.appstoreconnect/private_keys)"
}

usage() {
  sed -n '3,17p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
}

while (($#)); do
  case "$1" in
    ios|macos) TARGETS+=("$1"); shift ;;
    all) TARGETS+=(ios macos); shift ;;
    --upload) UPLOAD="true"; shift ;;
    --output-dir) (($# >= 2)) || die "--output-dir requires a value"; OUTPUT_DIR="$2"; OUTPUT_DIR_EXPLICIT="true"; shift 2 ;;
    --channel) (($# >= 2)) || die "--channel requires a value"; CHANNEL="$2"; shift 2 ;;
    --skip-clean) SKIP_CLEAN="true"; shift ;;
    --dry-run) DRY_RUN="true"; shift ;;
    --help|-h) usage; exit 0 ;;
    *) die "Unknown option: $1" ;;
  esac
done

((${#TARGETS[@]} > 0)) || TARGETS=(all)
expanded=()
for target in "${TARGETS[@]}"; do
  if [[ "${target}" == "all" ]]; then expanded+=(ios macos); else expanded+=("${target}"); fi
done
TARGETS=("${expanded[@]}")

if [[ "${OUTPUT_DIR}" != /* ]]; then
  if [[ "${OUTPUT_DIR_EXPLICIT}" == "true" ]]; then
    OUTPUT_DIR="${CALLER_PWD}/${OUTPUT_DIR}"
  else
    OUTPUT_DIR="${PROJECT_ROOT}/${OUTPUT_DIR}"
  fi
fi

if [[ -n "${ASC_API_KEY_PATH:-}" && "${ASC_API_KEY_PATH}" != /* && -e "${ASC_API_KEY_PATH}" ]]; then
  ASC_API_KEY_PATH="$(cd "$(dirname "${ASC_API_KEY_PATH}")" && pwd)/$(basename "${ASC_API_KEY_PATH}")"
fi

cd "${PROJECT_ROOT}"

[[ "$(uname -s)" == "Darwin" ]] || die "Apple builds require macOS"
[[ "${UPLOAD}" != "true" ]] || require_upload_credentials
command -v flutter >/dev/null 2>&1 || die "flutter not found in PATH"
command -v xcodebuild >/dev/null 2>&1 || die "xcodebuild not found; install Xcode"

if [[ "${DRY_RUN}" != "true" ]]; then
  if ! output_abs="$(mkdir -p "${OUTPUT_DIR}" && cd "${OUTPUT_DIR}" && pwd)"; then
    die "Could not create output dir: ${OUTPUT_DIR}"
  fi
  OUTPUT_DIR="${output_abs}"
fi

# 本流程用钥匙串签名，先确认机器上确实有可分发的证书，否则 archive 成功但 export 会失败。
if [[ "${DRY_RUN}" != "true" ]]; then
  identities="$(security find-identity -v -p codesigning 2>/dev/null || true)"
  if ! grep -q 'Apple Distribution' <<<"${identities}"; then
    die "钥匙串里没有 Apple Distribution 证书：Xcode → Settings → Accounts 登录开发者账号并下载证书后再试"
  fi
  log "签名证书：$(grep 'Apple Distribution' <<<"${identities}" | head -1 | sed 's/^ *[0-9]*) //')"
fi
log "Xcode：$(xcodebuild -version | head -1)"

main_bundle_id() {
  local platform="$1" bid=""
  if [[ -f "${PROJECT_ROOT}/${platform}/Runner/Configs/AppInfo.xcconfig" ]]; then
    bid="$(sed -n 's/^PRODUCT_BUNDLE_IDENTIFIER[[:space:]]*=[[:space:]]*\([A-Za-z0-9._-]*\).*/\1/p' \
      "${PROJECT_ROOT}/${platform}/Runner/Configs/AppInfo.xcconfig" | head -1)"
  fi
  if [[ -z "${bid}" ]]; then
    bid="$(sed -n 's/.*PRODUCT_BUNDLE_IDENTIFIER = \([A-Za-z0-9._-]*\);.*/\1/p' \
      "${PROJECT_ROOT}/${platform}/Runner.xcodeproj/project.pbxproj" |
      grep -vE '\.RunnerTests$' | head -1)"
  fi
  printf '%s' "${bid}"
}

verify_bundles=()
for target in "${TARGETS[@]}"; do
  bundle_id="$(main_bundle_id "${target}")"
  if [[ -n "${bundle_id}" ]]; then
    if [[ "${bundle_id}" == com.example.* ]]; then
      log "提示：${target} 的 Bundle ID 是占位值 ${bundle_id}，上架前请修改并在 ASC 注册对应 App ID"
    fi
    verify_bundles+=("${bundle_id}")
  fi
done

for target in "${TARGETS[@]}"; do
  log "构建 ${target}（本地签名）"
  args=(build "${target}" --local-signing --channel "${CHANNEL}" --output-dir "${OUTPUT_DIR}")
  [[ "${SKIP_CLEAN}" == "true" ]] && args+=(--skip-clean)
  [[ "${DRY_RUN}" == "true" ]] && args+=(--dry-run)
  bash "${SCRIPT_DIR}/release.sh" "${args[@]}"
done

if [[ "${UPLOAD}" != "true" ]]; then
  log "产物位于 ${OUTPUT_DIR}"
  log "上传 App Store Connect：scripts/release-apple.sh ${TARGETS[*]} --upload"
  exit 0
fi

[[ "${DRY_RUN}" == "true" ]] || command -v xcrun >/dev/null 2>&1 || die "xcrun not found"

if [[ "${DRY_RUN}" != "true" && ${#verify_bundles[@]} -gt 0 ]]; then
  bash "${SCRIPT_DIR}/verify_asc_key.sh" "${verify_bundles[@]}"
fi

for target in "${TARGETS[@]}"; do
  args=(upload-asc "${target}" --output-dir "${OUTPUT_DIR}")
  [[ "${DRY_RUN}" == "true" ]] && args+=(--dry-run)
  bash "${SCRIPT_DIR}/release.sh" "${args[@]}"
done
log "完成：构建已上传 App Store Connect（还需在 ASC 侧提交审核）"
