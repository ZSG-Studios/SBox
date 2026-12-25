# One script's log -> one line per check: "<PASS|FAIL|LOOK|NOTRUN> <tab> row <tab> script <tab> text".
# A check is a line, or a " | " separated part of one, that STARTS with a row id and then says True, False, LOOK or NOTRUN.
# Words inside brackets are description, not a verdict. Lines naming a row and True/False that are not in that shape
# come out as UNREAD, so a badly written check shows up and is never counted.
# Usage: awk -v script=NAME -f parse.awk NAME.log
function bare(t) { while (gsub(/\([^()]*\)/, "", t) || gsub(/\[[^][]*\]/, "", t)) ; return t }
BEGIN { OFS = "\t"; id_re = "^(H2|U[1-6]|[BDRCPL]|REQ)-[0-9]+|^SETUP|^Q-[A-Z]+" }
/^ *==/ || /^ *NOTE/ { next }
{
	sub(/\r$/, ""); gsub(/\t/, " "); n = split($0, part, / \| /); found = 0
	for (k = 1; k <= n; k++) {
		t = part[k]; sub(/^ +/, "", t)
		if (!match(t, id_re)) continue
		id = substr(t, 1, RLENGTH); rest = substr(t, RLENGTH + 1)
		if (rest ~ /^[A-Za-z0-9]/) continue
		rest = " " bare(rest) " "
		if (!match(rest, /[^A-Za-z0-9_](True|False|LOOK|NOTRUN)[^A-Za-z0-9_]/)) continue
		v = substr(rest, RSTART + 1, RLENGTH - 2)
		v = v == "True" ? "PASS" : v == "False" ? "FAIL" : v
		# The check itself broke, or its control failed: nothing was shown either way.
		if (v == "FAIL" && (t ~ /False *[([](check did not run|not proven)/ || t ~ /[([]not proven:/ || t ~ /error CS[0-9]/)) v = "NOTRUN"
		print v, id, script, t; found = 1
	}
	if (!found && $0 ~ /(^|[^A-Za-z0-9-])(H2|U[1-6]|[BDRCPL]|REQ)-[0-9]+/ && $0 ~ /(^|[^A-Za-z0-9_])(True|False)([^A-Za-z0-9_]|$)/) print "UNREAD", "-", script, $0
}
