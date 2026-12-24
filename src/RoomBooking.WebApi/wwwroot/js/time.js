const minute = 60_000;
const day = 24 * 60 * minute;
const datePattern = /^(\d{4})-(\d{2})-(\d{2})$/;
const timePattern = /^(\d{2}):(\d{2})(?::(\d{2}))?$/;
const twoDigits = value => String(value).padStart(2, "0");

function utcValue(year, month, date, hour = 0, minutes = 0, second = 0) {
    // setUTCFullYear preserves years 0001–0099, which Date.UTC interprets as 1901–1999.
    const value = new Date(0);
    value.setUTCFullYear(year, month - 1, date);
    value.setUTCHours(hour, minutes, second, 0);
    return value.getTime();
}

function calendarDate(year, month, date) {
    return `${String(year).padStart(4, "0")}-${twoDigits(month)}-${twoDigits(date)}`;
}

function parseDate(text) {
    const match = datePattern.exec(text);
    if (!match) throw new Error("Укажите корректную календарную дату.");

    const [year, month, date] = match.slice(1).map(Number);
    const expected = new Date(utcValue(year, month, date));
    if (year < 1 || expected.getUTCFullYear() !== year
        || expected.getUTCMonth() + 1 !== month || expected.getUTCDate() !== date) {
        throw new Error("Укажите корректную календарную дату.");
    }
    return [year, month, date];
}

export function shiftDate(date, days) {
    const next = new Date(utcValue(...parseDate(date)) + days * day);
    const year = next.getUTCFullYear();
    if (year < 1 || year > 9999) return null;
    return calendarDate(year, next.getUTCMonth() + 1, next.getUTCDate());
}

export function createUniversityTime(zone) {
    let partsFormatter;
    try {
        partsFormatter = new Intl.DateTimeFormat("en-GB", {
            timeZone: zone,
            calendar: "gregory",
            numberingSystem: "latn",
            era: "short",
            year: "numeric", month: "2-digit", day: "2-digit",
            hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23"
        });
    } catch (error) {
        if (!(error instanceof RangeError)) throw error;
        throw new Error(`Браузер не поддерживает часовой пояс университета (${zone}).`);
    }

    const dateFormatter = new Intl.DateTimeFormat("ru-RU", {
        timeZone: zone, calendar: "gregory", year: "numeric", month: "long", day: "numeric"
    });
    let cachedDate;
    let cachedOffsets;

    function components(instant) {
        const parts = Object.fromEntries(partsFormatter.formatToParts(instant).map(part => [part.type, part.value]));
        return [parts.era === "BC" ? 1 - Number(parts.year) : Number(parts.year),
            Number(parts.month), Number(parts.day), Number(parts.hour), Number(parts.minute), Number(parts.second)];
    }

    function offsetsFor(date, base) {
        if (date === cachedDate) return cachedOffsets;

        // Probe both sides of the local day. IANA offsets are within 24 hours of UTC,
        // and their regimes are longer than the 30-minute probe spacing. Derive offsets
        // from calendar components so even historical offsets with seconds are preserved.
        const offsets = new Set();
        for (let probe = base - 26 * 60 * minute; probe <= base + day + 26 * 60 * minute; probe += 30 * minute) {
            offsets.add(utcValue(...components(probe)) - probe);
        }
        cachedDate = date;
        cachedOffsets = [...offsets];
        return cachedOffsets;
    }

    function candidates(expected, offsets) {
        const wallTime = utcValue(...expected);
        return offsets.map(offset => wallTime - offset)
            .filter(instant => {
                const year = new Date(instant).getUTCFullYear();
                return year >= 1 && year <= 9999
                    && components(instant).every((part, index) => part === expected[index]);
            })
            .sort((left, right) => left - right);
    }

    function toUtc(date, time) {
        const dateParts = parseDate(date);
        const match = timePattern.exec(time);
        const hour = Number(match?.[1]);
        const minutes = Number(match?.[2]);
        const seconds = Number(match?.[3] ?? 0);
        if (!match || hour > 23 || minutes > 59 || seconds > 59) {
            throw new Error("Укажите корректное время начала и окончания.");
        }

        const matches = candidates([...dateParts, hour, minutes, seconds], offsetsFor(date, utcValue(...dateParts)));
        if (matches.length === 0) throw new Error(`Время ${time} не существует в часовом поясе университета в этот день.`);
        if (matches.length > 1) throw new Error(`Время ${time} неоднозначно в часовом поясе университета. Выберите другое время.`);
        return new Date(matches[0]).toISOString();
    }

    function localInput(instant) {
        const [year, month, date, hour, minutes, seconds] = components(new Date(instant));
        const time = `${twoDigits(hour)}:${twoDigits(minutes)}${seconds ? `:${twoDigits(seconds)}` : ""}`;
        return { date: calendarDate(year, month, date), time };
    }

    function workingPeriod(date) {
        const dateParts = parseDate(date);
        const offsets = offsetsFor(date, utcValue(...dateParts));

        // These boundaries are only for displaying free slots. On a clock change,
        // use the first representable minute at or after each boundary.
        function boundary(hour, atEnd) {
            for (let minutes = hour * 60; minutes < 24 * 60; minutes++) {
                const matches = candidates([...dateParts, Math.floor(minutes / 60), minutes % 60, 0], offsets);
                if (matches.length) return atEnd ? matches.at(-1) : matches[0];
            }
            return null;
        }

        const start = boundary(8, false);
        const end = boundary(22, true);
        return start !== null && end !== null && start < end ? { start, end } : null;
    }

    function formatDate(instant) {
        return dateFormatter.format(new Date(instant));
    }

    function formatRange(start, end) {
        const first = localInput(start);
        const last = localInput(end);
        if (first.date === last.date) return `${first.time}–${last.time}`;
        return `${formatDate(start)}, ${first.time} — ${formatDate(end)}, ${last.time}`;
    }

    return {
        today: (now = Date.now()) => localInput(now).date,
        localInput,
        toUtc,
        workingPeriod,
        formatDate,
        formatRange,
        formatDateTime: instant => `${formatDate(instant)}, ${localInput(instant).time}`
    };
}
