import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { test } from "node:test";

// Load the browser's ES module without requiring a package.json or dependencies.
const source = await readFile(new URL("../../src/RoomBooking.WebApi/wwwroot/js/time.js", import.meta.url), "utf8");
const { createUniversityTime, shiftDate } = await import(`data:text/javascript,${encodeURIComponent(source)}`);

const ural = createUniversityTime("Asia/Yekaterinburg");
const newYork = createUniversityTime("America/New_York");

test("uses the university date and time on both sides of UTC midnight", () => {
    const instant = new Date("2027-01-04T20:30:00Z");
    assert.equal(ural.today(instant), "2027-01-05");
    assert.equal(newYork.today(instant), "2027-01-04");
    assert.deepEqual(ural.localInput(instant), { date: "2027-01-05", time: "01:30" });
    assert.equal(ural.toUtc("2027-01-05", "01:30"), instant.toISOString());
});

test("preserves local hours with distinct seasonal and fractional UTC offsets", () => {
    assert.equal(newYork.toUtc("2027-03-07", "10:00"), "2027-03-07T15:00:00.000Z");
    assert.equal(newYork.toUtc("2027-03-14", "10:00"), "2027-03-14T14:00:00.000Z");
    const kathmandu = createUniversityTime("Asia/Kathmandu");
    assert.equal(kathmandu.toUtc("2027-01-05", "10:30:15"), "2027-01-05T04:45:15.000Z");
});

test("rejects skipped and repeated local times, including a half-hour transition", () => {
    assert.throws(() => newYork.toUtc("2027-03-14", "02:30"), /не существует/);
    assert.throws(() => newYork.toUtc("2027-11-07", "01:30"), /неоднозначно/);
    assert.equal(newYork.toUtc("2027-11-07", "02:00"), "2027-11-07T07:00:00.000Z");
    const lordHowe = createUniversityTime("Australia/Lord_Howe");
    assert.throws(() => lordHowe.toUtc("2027-04-04", "01:45"), /неоднозначно/);
    assert.throws(() => lordHowe.toUtc("2027-10-03", "02:15"), /не существует/);
});

test("navigates calendar days even across offset transitions, year boundaries and leap days", () => {
    assert.equal(shiftDate("2027-03-14", 1), "2027-03-15");
    assert.equal(shiftDate("2027-11-07", -1), "2027-11-06");
    assert.equal(shiftDate("2026-12-31", 1), "2027-01-01");
    assert.equal(shiftDate("2028-03-01", -1), "2028-02-29");
    assert.equal(shiftDate("0001-01-01", -1), null);
});

test("rejects invalid dates, clock input, skipped days and unsupported zones", () => {
    assert.throws(() => ural.toUtc("2027-02-29", "10:00"), /дату/);
    assert.throws(() => ural.toUtc("2027-02-28", "24:00"), /время/);
    assert.throws(() => createUniversityTime("Pacific/Apia").toUtc("2011-12-30", "10:00"), /не существует/);
    assert.throws(() => createUniversityTime("Etc/NoSuchZone"), /не поддерживает/);
});

test("clips the displayed working period in the university calendar", () => {
    const work = newYork.workingPeriod("2027-03-14");
    assert.equal(new Date(work.start).toISOString(), "2027-03-14T12:00:00.000Z");
    assert.equal(new Date(work.end).toISOString(), "2027-03-15T02:00:00.000Z");
    assert.equal(createUniversityTime("Pacific/Apia").workingPeriod("2011-12-30"), null);
});
