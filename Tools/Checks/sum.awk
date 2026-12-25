# Checks (parse.awk) -> one line per row: "<PASS|FAIL|LOOK|NOTRUN> <row> <scripts> <first line that decided it>".
# Also reads "DECLARED <tab> row <tab> script" (a row the script says it covers) and "UNFINISHED <tab> - <tab> script <tab> why".
# Order: FAIL beats NOTRUN beats LOOK beats PASS. A PASS from a script that did not finish is NOTRUN: its later checks
# for that row may have failed. A declared row with no check line is NOTRUN.
BEGIN { FS = "\t"; rank["PASS"] = 1; rank["LOOK"] = 2; rank["NOTRUN"] = 3; rank["FAIL"] = 4 }
$1 == "UNFINISHED" { broke[$3] = $4; next }
$1 == "DECLARED" { declared[$2 SUBSEP $3] = 1; next }
$1 in rank { n++; v[n] = $1; row[n] = $2; s[n] = $3; text[n] = $4; said[$2 SUBSEP $3] = 1 }
END {
	for (i = 1; i <= n; i++) {
		if (v[i] == "PASS" && s[i] in broke) { v[i] = "NOTRUN"; text[i] = broke[s[i]] }
		add(row[i], s[i], v[i], text[i])
	}
	for (key in declared) if (!(key in said)) { split(key, p, SUBSEP); add(p[1], p[2], "NOTRUN", (p[2] in broke ? broke[p[2]] : "no check line from the script")) }
	for (r in best) printf "%s %s %s %s\n", best[r], r, who[r], (best[r] == "PASS" ? "" : substr(why[r], 1, 240))
}
function add(r, script, verdict, line) {
	if (index("," who[r] ",", "," script ",") == 0) who[r] = who[r] (who[r] == "" ? "" : ",") script
	if (!(r in best) || rank[verdict] > rank[best[r]]) { best[r] = verdict; why[r] = line }
}
