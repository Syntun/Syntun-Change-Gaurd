#!/usr/bin/env bash
set -euo pipefail
umask 077
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
version=$(cat desktop/release/version.txt)
mkdir -p dist
if [[ "$version" = "1.2.0" ]]; then
  openssl rand -hex 32 > "$work/password"
  keytool -genkeypair -storetype PKCS12 -keystore "$work/signing.p12" -storepass:file "$work/password" -alias syntun -keyalg RSA -keysize 3072 -validity 10000 -dname "CN=Syntun Change Guard, O=Syntun"
  tar -cf "$work/signer.tar" -C "$work" signing.p12 password
  openssl cms -encrypt -binary -aes-256-cbc -outform DER -in "$work/signer.tar" -out dist/android-signer.cms android/recovery.crt
else
  gh release download v1.2.0 --pattern 'android-signer.cms' --dir "$work"
  : "${ANDROID_RECOVERY_PEM:?Set ANDROID_RECOVERY_PEM to reuse the release signing identity}"
  printf '%s\n' "$ANDROID_RECOVERY_PEM" > "$work/key.pem"
  openssl cms -decrypt -binary -inform DER -in "$work/android-signer.cms" -inkey "$work/key.pem" -out "$work/signer.tar"
  tar -xf "$work/signer.tar" -C "$work" signing.p12 password
fi
apk="dist/SyntunChangeGuard-$version-android.apk"
signer="$ANDROID_HOME/build-tools/35.0.0/apksigner"
"$signer" sign --ks "$work/signing.p12" --ks-pass "file:$work/password" --out "$apk" "$(find android/build/outputs/apk/release -name "*-unsigned.apk" -print -quit)"
"$signer" verify --verbose --print-certs "$apk"
rm -f "$apk.idsig"
(cd dist && sha256sum *.apk > "$(basename "$apk").sha256")
