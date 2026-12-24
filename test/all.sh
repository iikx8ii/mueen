#!/bin/sh
# كل الاختبارات معًا: يبني مرة ثم يشغّلها متوازية
cd "$(dirname "$0")/.." || exit 1
dotnet build test/Dev -c Release -v q -nologo > /dev/null 2>&1 || { dotnet build test/Dev -c Release -v q -nologo | grep error | sort -u; exit 1; }
d=$(mktemp -d); for x in auto find word talk book tour link fetch; do (TMPDIR=$d/$x; mkdir -p $TMPDIR; export TMPDIR; if command -v cygpath > /dev/null; then TMP=$(cygpath -w "$TMPDIR"); TEMP=$TMP; export TMP TEMP; fi; timeout 170 dotnet run --project test/Dev -c Release --no-build -- $x $([ $x = fetch ] || echo .) > $d/$x.txt 2>&1; echo $? > $d/$x.code) & done; wait
bad=0; for x in auto find word talk book tour link fetch; do echo "$x: نجح $(grep -c '^  نجح' $d/$x.txt)، فشل $(grep -c '^\*\*فشل' $d/$x.txt)، رمز $(cat $d/$x.code)"; [ "$(cat $d/$x.code)" = 0 ] || { bad=1; grep -E -A3 'فشل\*\*|\*\*فشل|Unhandled' $d/$x.txt | cut -c1-900 | head -30; }; done; exit $bad
