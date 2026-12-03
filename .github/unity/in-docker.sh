#!/usr/bin/env bash
# Runs inside the Unity image: activate, build for the web (imports + asset check), then the play test.
set -u
OUT=/ws/ci-out
P=/ws/unity/Embervale
S=$OUT/summary.txt

# --- licence
if [ -n "${UNITY_SERIAL:-}" ]; then
  unity-editor -batchmode -nographics -quit -logFile "$OUT/activate.log" -serial "$UNITY_SERIAL" -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD"
else
  LIC=/root/.local/share/unity3d/Unity
  mkdir -p "$LIC"
  printf '%s' "$UNITY_LICENSE" > "$LIC/Unity_lic.ulf"
  unity-editor -batchmode -nographics -quit -logFile "$OUT/activate.log" -manualLicenseFile "$LIC/Unity_lic.ulf"
fi
echo "activate exit $?" >> "$S"

# --- import, asset check and web build
unity-editor -batchmode -nographics -quit -projectPath "$P" -buildTarget WebGL \
  -executeMethod Embervale.EditorTools.CI.BuildWebGL -logFile "$OUT/build.log"
BUILD=$?
echo "build exit $BUILD" >> "$S"

# --- the game plays itself
unity-editor -batchmode -nographics -projectPath "$P" -buildTarget WebGL \
  -runTests -testPlatform PlayMode -testResults "$OUT/tests.xml" -logFile "$OUT/tests.log"
TESTS=$?
echo "tests exit $TESTS" >> "$S"

# --- short report
{
  echo
  echo "== compile errors"
  grep -hE "error CS[0-9]+" "$OUT/build.log" "$OUT/tests.log" 2>/dev/null | sort -u | head -60
  echo "== asset check"
  cat "$P/Builds/check.txt" 2>/dev/null || echo "(no check.txt)"
  echo "== errors during build"
  grep -E "^\[(Error|Exception)\]" "$P/Builds/build-messages.txt" 2>/dev/null | sort | uniq -c | sort -rn | head -40
  grep "^BUILD" "$P/Builds/build-messages.txt" 2>/dev/null
  echo "== play test"
  grep -oE '<test-run [^>]*' "$OUT/tests.xml" 2>/dev/null | head -1
  grep -A12 "<failure>" "$OUT/tests.xml" 2>/dev/null | head -60
  grep -hE "\[smoke\]" "$OUT/tests.log" 2>/dev/null | head -20
  echo "== licence"
  grep -iE "licen[sc]e|activation" "$OUT/activate.log" 2>/dev/null | tail -8
} >> "$S"
if [ $BUILD -eq 0 ] && [ $TESTS -eq 0 ]; then echo "RESULT OK" >> "$S"; else echo "RESULT FAILED (build $BUILD, tests $TESTS)" >> "$S"; fi
chmod -R a+rwX "$OUT" "$P/Library" "$P/Builds" 2>/dev/null || true
