"""Test-only oracle generator (D-163/D-164): writes rrule-oracle.jsonl for RecurrenceOracleTests.

python-dateutil is run as a black box (its source is not read: clean room, D-427). Each line is
{"dtstart": "...", "rule": "...", "expected": [...]}, with floating (wall-clock) times, DTSTART synchronized with
the rule (dateutil does not count an unsynchronized DTSTART, RFC 5545 does), the first 40 instances in the
15 years from DTSTART.

Re-run:  python3 generate_rrule_oracle.py   (python-dateutil 2.9.0.post0 produced the committed file)
"""
import json, random, datetime, itertools, os
from dateutil.rrule import rrulestr

random.seed(5545)
DAYS = ["MO", "TU", "WE", "TH", "FR", "SA", "SU"]

# Rule shapes from RFC 5545 section 3.8.5.3 (DTSTART as there, rules as there).
RFC = [
    ("19970902T090000", "FREQ=DAILY;COUNT=10"),
    ("19970902T090000", "FREQ=DAILY;UNTIL=19971224T000000"),
    ("19970902T090000", "FREQ=DAILY;INTERVAL=2"),
    ("19970902T090000", "FREQ=DAILY;INTERVAL=10;COUNT=5"),
    ("19980101T090000", "FREQ=YEARLY;UNTIL=20000131T140000;BYMONTH=1;BYDAY=SU,MO,TU,WE,TH,FR,SA"),
    ("19980101T090000", "FREQ=DAILY;UNTIL=20000131T140000;BYMONTH=1"),
    ("19970902T090000", "FREQ=WEEKLY;COUNT=10"),
    ("19970902T090000", "FREQ=WEEKLY;UNTIL=19971224T000000"),
    ("19970902T090000", "FREQ=WEEKLY;INTERVAL=2;WKST=SU"),
    ("19970902T090000", "FREQ=WEEKLY;UNTIL=19971007T000000;WKST=SU;BYDAY=TU,TH"),
    ("19970901T090000", "FREQ=WEEKLY;INTERVAL=2;UNTIL=19971224T000000;WKST=SU;BYDAY=MO,WE,FR"),
    ("19970902T090000", "FREQ=WEEKLY;INTERVAL=2;COUNT=8;WKST=SU;BYDAY=TU,TH"),
    ("19970905T090000", "FREQ=MONTHLY;COUNT=10;BYDAY=1FR"),
    ("19970905T090000", "FREQ=MONTHLY;UNTIL=19971224T000000;BYDAY=1FR"),
    ("19970907T090000", "FREQ=MONTHLY;INTERVAL=2;COUNT=10;BYDAY=1SU,-1SU"),
    ("19970922T090000", "FREQ=MONTHLY;COUNT=6;BYDAY=-2MO"),
    ("19970928T090000", "FREQ=MONTHLY;BYMONTHDAY=-3"),
    ("19970902T090000", "FREQ=MONTHLY;COUNT=10;BYMONTHDAY=2,15"),
    ("19970930T090000", "FREQ=MONTHLY;COUNT=10;BYMONTHDAY=1,-1"),
    ("19970910T090000", "FREQ=MONTHLY;INTERVAL=18;COUNT=10;BYMONTHDAY=10,11,12,13,14,15"),
    ("19970902T090000", "FREQ=MONTHLY;INTERVAL=2;BYDAY=TU"),
    ("19970610T090000", "FREQ=YEARLY;COUNT=10;BYMONTH=6,7"),
    ("19970310T090000", "FREQ=YEARLY;INTERVAL=2;COUNT=10;BYMONTH=1,2,3"),
    ("19970101T090000", "FREQ=YEARLY;INTERVAL=3;COUNT=10;BYYEARDAY=1,100,200"),
    ("19970519T090000", "FREQ=YEARLY;BYDAY=20MO"),
    ("19970512T090000", "FREQ=YEARLY;BYWEEKNO=20;BYDAY=MO"),
    ("19970313T090000", "FREQ=YEARLY;BYMONTH=3;BYDAY=TH"),
    ("19970605T090000", "FREQ=YEARLY;BYDAY=TH;BYMONTH=6,7,8"),
    ("19980213T090000", "FREQ=MONTHLY;BYDAY=FR;BYMONTHDAY=13"),
    ("19970913T090000", "FREQ=MONTHLY;BYDAY=SA;BYMONTHDAY=7,8,9,10,11,12,13"),
    ("19961105T090000", "FREQ=YEARLY;INTERVAL=4;BYMONTH=11;BYDAY=TU;BYMONTHDAY=2,3,4,5,6,7,8"),
    ("19970904T090000", "FREQ=MONTHLY;COUNT=3;BYDAY=TU,WE,TH;BYSETPOS=3"),
    ("19970929T090000", "FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-2"),
    ("19970902T090000", "FREQ=HOURLY;INTERVAL=3;UNTIL=19970902T170000"),
    ("19970902T090000", "FREQ=MINUTELY;INTERVAL=15;COUNT=6"),
    ("19970902T090000", "FREQ=MINUTELY;INTERVAL=90;COUNT=4"),
    ("19970902T090000", "FREQ=DAILY;BYHOUR=9,10,11,12,13,14,15,16;BYMINUTE=0,20,40"),
    ("19970902T090000", "FREQ=MINUTELY;INTERVAL=20;BYHOUR=9,10,11,12,13,14,15,16"),
    ("19970805T090000", "FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=MO"),
    ("19970805T090000", "FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=SU"),
    ("20070115T090000", "FREQ=MONTHLY;BYMONTHDAY=15,30;COUNT=5"),
]

def fmt(d): return d.strftime("%Y%m%dT%H%M%S")

def pick(xs, lo=1, hi=3): return random.sample(xs, random.randint(lo, min(hi, len(xs))))

def random_rule():
    freq = random.choice(["YEARLY"] * 4 + ["MONTHLY"] * 4 + ["WEEKLY"] * 3 + ["DAILY"] * 3 + ["HOURLY", "MINUTELY"])
    parts = ["FREQ=" + freq]
    if random.random() < 0.4: parts.append("INTERVAL=%d" % random.randint(2, 5))
    if random.random() < 0.3: parts.append("WKST=" + random.choice(DAYS))
    if freq == "YEARLY":
        r = random.random()
        if r < 0.25: parts.append("BYMONTH=" + ",".join(map(str, sorted(pick(range(1, 13))))))
        if r > 0.6 and random.random() < 0.5: parts.append("BYWEEKNO=" + ",".join(map(str, pick(list(range(1, 53)) + [-1, -2]))))
        elif random.random() < 0.2: parts.append("BYYEARDAY=" + ",".join(map(str, pick(list(range(1, 366)) + [-1, -10]))))
        if random.random() < 0.3: parts.append("BYMONTHDAY=" + ",".join(map(str, pick(list(range(1, 32)) + [-1, -2]))))
        if random.random() < 0.5:
            if "BYWEEKNO" in ";".join(parts) or "BYMONTHDAY" in ";".join(parts) or "BYYEARDAY" in ";".join(parts):
                parts.append("BYDAY=" + ",".join(pick(DAYS)))
            else:
                parts.append("BYDAY=" + ",".join(random.choice(["", "1", "2", "-1", "3", "-2"]) + d for d in pick(DAYS, 1, 2)))
    elif freq == "MONTHLY":
        if random.random() < 0.3: parts.append("BYMONTH=" + ",".join(map(str, sorted(pick(range(1, 13), 1, 6)))))
        if random.random() < 0.5: parts.append("BYMONTHDAY=" + ",".join(map(str, pick(list(range(1, 32)) + [-1, -3]))))
        if random.random() < 0.6:
            if "BYMONTHDAY" in ";".join(parts): parts.append("BYDAY=" + ",".join(pick(DAYS)))
            else: parts.append("BYDAY=" + ",".join(random.choice(["", "1", "2", "-1", "4"]) + d for d in pick(DAYS, 1, 3)))
    elif freq == "WEEKLY":
        if random.random() < 0.7: parts.append("BYDAY=" + ",".join(pick(DAYS, 1, 4)))
        if random.random() < 0.2: parts.append("BYMONTH=" + ",".join(map(str, sorted(pick(range(1, 13), 1, 6)))))
    elif freq == "DAILY":
        if random.random() < 0.3: parts.append("BYDAY=" + ",".join(pick(DAYS, 1, 5)))
        if random.random() < 0.2: parts.append("BYMONTHDAY=" + ",".join(map(str, pick(list(range(1, 32)) + [-1]))))
        if random.random() < 0.2: parts.append("BYMONTH=" + ",".join(map(str, sorted(pick(range(1, 13), 1, 6)))))
        if random.random() < 0.2: parts.append("BYHOUR=" + ",".join(map(str, sorted(pick(range(0, 24), 1, 3)))))
    else:
        if random.random() < 0.4: parts.append("BYHOUR=" + ",".join(map(str, sorted(pick(range(0, 24), 1, 4)))))
        if freq == "MINUTELY" and random.random() < 0.4: parts.append("BYMINUTE=" + ",".join(map(str, sorted(pick(range(0, 60), 1, 4)))))
        if random.random() < 0.2: parts.append("BYDAY=" + ",".join(pick(DAYS, 1, 3)))
    if random.random() < 0.25 and freq in ("YEARLY", "MONTHLY", "WEEKLY"):
        parts.append("BYSETPOS=" + ",".join(map(str, pick([1, 2, 3, -1, -2], 1, 2))))
    r = random.random()
    if r < 0.3: parts.append("COUNT=%d" % random.randint(1, 30))
    return ";".join(parts)

def expected(dtstart, rule):
    rr = rrulestr("RRULE:" + rule, dtstart=dtstart)
    end = dtstart.replace(year=dtstart.year + 15)
    out = list(itertools.islice((d for d in rr if d < end), 40))
    return out

cases = []
for ds, rule in RFC:
    d = datetime.datetime.strptime(ds, "%Y%m%dT%H%M%S")
    cases.append((d, rule, "rfc5545"))
tries = 0
while len(cases) < 1600 and tries < 200000:
    tries += 1
    rule = random_rule()
    d = datetime.datetime(random.randint(1995, 2030), random.randint(1, 12), random.randint(1, 28), random.randint(0, 23), random.choice([0, 15, 30, 45]))
    try:
        ex = expected(d, rule)
    except Exception:
        continue
    if not ex or ex[0] != d:   # keep only rules synchronized with DTSTART
        continue
    cases.append((d, rule, "random"))

path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "rrule-oracle.jsonl")
with open(path, "w", encoding="utf-8", newline="\n") as f:
    for d, rule, origin in cases:
        ex = expected(d, rule)
        f.write(json.dumps({"origin": origin, "dtstart": fmt(d), "rule": rule, "expected": [fmt(x) for x in ex]}) + "\n")
print(len(cases), "cases written to", path)
