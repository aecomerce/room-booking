import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { randomUUID } from "node:crypto";
import { once } from "node:events";
import { mkdtemp, readFile, writeFile } from "node:fs/promises";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { fileURLToPath } from "node:url";

const chromeBinary = process.env.CHROME_BIN;
assert(chromeBinary, "Set CHROME_BIN to a local Chromium or Chrome executable.");
const project = fileURLToPath(new URL("../../src/RoomBooking.WebApi", import.meta.url));
const artifacts = await mkdtemp(join(tmpdir(), "roombooking-browser-"));
const children = new Set();
const errors = [];
const requests = [];
const responses = new Map();
const commands = new Map();
let nextCommand = 0;
let ws;
let intercept;

console.log(`Artifacts: ${artifacts}`);

function startProcess(command, args, options = {}) {
    const child = spawn(command, args, { stdio: ["pipe", "pipe", "pipe"], detached: true, ...options });
    const output = [];
    child.stdout.on("data", chunk => output.push(String(chunk)));
    child.stderr.on("data", chunk => output.push(String(chunk)));
    child.on("error", error => output.push(String(error)));
    child.on("close", () => children.delete(child));
    children.add(child);
    return { child, output };
}

async function stopProcess({ child }) {
    if (!children.has(child) || !child.pid) return;
    const closed = once(child, "close");
    process.kill(-child.pid, "SIGTERM");
    await closed;
}

async function waitFor(check, label) {
    for (let attempt = 0; attempt < 200; attempt++) {
        const result = await check();
        if (result) return result;
        await delay(75);
    }
    throw new Error(`Timed out: ${label}`);
}

async function localPort() {
    const socket = createServer().listen(0, "127.0.0.1");
    await once(socket, "listening");
    const { port } = socket.address();
    await new Promise(resolve => socket.close(resolve));
    return port;
}

async function startApi(database, zone, port) {
    const url = `http://127.0.0.1:${port}/`;
    const server = startProcess(process.env.DOTNET_BIN ?? "dotnet", [
        "run", "--no-build", "--no-restore", "--project", project, "--no-launch-profile", "--urls", url
    ], {
        env: { ...process.env, ConnectionStrings__RoomBooking: `Data Source=${database}`, University__TimeZoneId: zone }
    });
    try {
        await waitFor(async () => {
            try {
                const response = await fetch(new URL("configuration", url));
                return response.ok;
            } catch {
                return false;
            }
        }, "Web API startup");
        return { ...server, url };
    } catch (error) {
        throw new Error(server.output.join(""), { cause: error });
    }
}

function cdp(method, params = {}) {
    const id = ++nextCommand;
    return new Promise((resolve, reject) => {
        commands.set(id, { resolve, reject });
        ws.send(JSON.stringify({ id, method, params }));
    });
}

async function connect() {
    const profile = join(artifacts, "chrome-profile");
    const chrome = startProcess(chromeBinary, [
        "--headless=new", "--no-first-run", "--no-default-browser-check", "--disable-background-networking",
        "--remote-debugging-port=0", `--user-data-dir=${profile}`, "about:blank"
    ]);
    const portFile = await waitFor(() => readFile(join(profile, "DevToolsActivePort"), "utf8").catch(() => null),
        "Chrome DevTools port").catch(error => { throw new Error(chrome.output.join(""), { cause: error }); });
    const [port] = portFile.split("\n");
    const [tab] = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
    ws = new WebSocket(tab.webSocketDebuggerUrl);
    await new Promise((resolve, reject) => {
        ws.addEventListener("open", resolve, { once: true });
        ws.addEventListener("error", reject, { once: true });
    });
    ws.addEventListener("message", event => {
        const { id, method, params, result, error } = JSON.parse(event.data);
        if (id) {
            const command = commands.get(id);
            commands.delete(id);
            if (error) command.reject(new Error(error.message));
            else command.resolve(result);
        } else if (method === "Runtime.exceptionThrown") {
            errors.push(params.exceptionDetails.exception?.description ?? params.exceptionDetails.text);
        } else if (method === "Network.requestWillBeSent") {
            requests.push({ id: params.requestId, ...params.request });
        } else if (method === "Network.responseReceived") {
            responses.set(params.requestId, params.response.status);
        } else if (method === "Fetch.requestPaused") {
            if (intercept?.predicate(params.request)) intercept.paused.push(params.requestId);
            else cdp("Fetch.continueRequest", { requestId: params.requestId }).catch(error => errors.push(error.message));
        }
    });
    for (const domain of ["Runtime", "Network", "Page"]) await cdp(`${domain}.enable`);
    await cdp("Network.setCacheDisabled", { cacheDisabled: true });
}

async function evaluate(expression) {
    const { result, exceptionDetails } = await cdp("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true });
    if (exceptionDetails) throw new Error(exceptionDetails.exception?.description ?? exceptionDetails.text);
    return result.value;
}

const js = value => JSON.stringify(value);
const dom = (selector, suffix = "") => `document.querySelector(${js(selector)})${suffix}`;
async function click(selector) {
    const point = await evaluate(`(() => {
        const target = ${dom(selector)};
        target.scrollIntoView({ block: "center", inline: "nearest" });
        const rect = target.getBoundingClientRect();
        return {x: rect.x + rect.width / 2, y: rect.y + rect.height / 2};
    })()`);
    await cdp("Input.dispatchMouseEvent", { type: "mousePressed", button: "left", clickCount: 1, ...point });
    await cdp("Input.dispatchMouseEvent", { type: "mouseReleased", button: "left", clickCount: 1, ...point });
}
const visible = selector => evaluate(`Boolean(${dom(selector, "?.getClientRects().length")})`);
const text = selector => evaluate(dom(selector, "?.textContent"));
const waitVisible = selector => waitFor(() => visible(selector), selector);
const contains = (selector, expected) => waitFor(async () => (await text(selector))?.includes(expected), `${selector} displays ${expected}`);
const count = selector => evaluate(`document.querySelectorAll(${js(selector)}).length`);
const waitCount = (selector, total) => waitFor(async () => await count(selector) === total, `${selector} count ${total}`);
const setValue = (selector, value) => evaluate(`{
    const input = ${dom(selector)};
    input.value = ${js(value)};
    input.dispatchEvent(new Event("change", { bubbles: true }));
}`);
const submit = form => evaluate(dom(form, ".requestSubmit()"));

async function navigate(url) {
    const { errorText } = await cdp("Page.navigate", { url });
    assert.equal(errorText, undefined);
    await waitFor(async () => {
        try {
            return await evaluate(`location.href === ${js(url)} && document.readyState === "complete"`);
        } catch {
            return false;
        }
    }, url);
}

async function selectRole(role) {
    const option = await evaluate(`[...document.querySelector("#current-user").options].find(option => option.text.includes(${js(role)}))?.value`);
    assert(option);
    await setValue("#current-user", option);
    return option;
}

async function page(section) {
    await click(`nav a[data-section="${section}"]`);
    await waitVisible(`#${section}-view`);
}

async function openFirstRoom() {
    if (!(await visible("#rooms-view"))) await page("rooms");
    await waitVisible(".room-card a");
    await click(".room-card a");
    await waitVisible("#schedule-view");
    await waitVisible(".interval");
}

async function chooseDate(date) {
    await setValue("#schedule-date", date);
    await waitFor(async () => await evaluate(dom("#create-date", ".value")) === date, date);
    await waitVisible(".interval");
}

async function fillHours(start, end) {
    await setValue("#create-start", start);
    await setValue("#create-end", end);
}

function dateAfter(date, days) {
    return new Date(Date.parse(`${date}T12:00:00Z`) + days * 86_400_000).toISOString().split("T")[0];
}

function nextMonday(date) {
    const weekday = new Date(`${date}T12:00:00Z`).getUTCDay();
    return dateAfter(date, (8 - weekday) % 7 || 7);
}

async function json(path, userId) {
    return evaluate(`fetch(${js(path)}, {headers: ${js(userId ? { "X-User-Id": userId } : {})}})
        .then(response => response.json())`);
}

function lastPost() {
    return requests.filter(request => request.method === "POST" && request.url.endsWith("/bookings")).at(-1);
}

async function post(start, end, message, status) {
    const before = lastPost();
    await fillHours(start, end);
    await click("#create-submit");
    await contains(status === 201 ? "#notice" : "#create-error", message);
    if (status) await waitFor(() => lastPost() !== before && responses.get(lastPost().id) === status, `POST status ${status}`);
    else if (status === undefined) assert.equal(lastPost(), before);
}

async function measure(width) {
    await cdp("Emulation.setDeviceMetricsOverride", { width, height: width < 600 ? 844 : 900, deviceScaleFactor: 1, mobile: width < 600 });
    await waitFor(() => evaluate(`innerWidth === ${width}`), `viewport ${width}`);
    assert.equal(await evaluate("document.documentElement.scrollWidth <= innerWidth"), true, `horizontal overflow at ${width}px`);
    assert.equal(await evaluate(`[...document.querySelectorAll(".notice:empty, .feedback:empty")]
        .every(message => message.offsetHeight === 0)`), true, "empty announcements take no visible space");
    assert.equal(await evaluate(`[...document.querySelectorAll(".card-actions button, #refresh-notifications")]
        .filter(button => button.getClientRects().length)
        .every(button => {
            const label = document.createRange();
            label.selectNodeContents(button);
            const style = getComputedStyle(button);
            const available = button.getBoundingClientRect().width - parseFloat(style.paddingLeft)
                - parseFloat(style.paddingRight) - parseFloat(style.borderLeftWidth) - parseFloat(style.borderRightWidth);
            return label.getClientRects().length === 1 && label.getBoundingClientRect().width <= available + 0.5;
        })`), true, `button labels fit at ${width}px`);
}

async function screenshot(name, width, fullPage = true) {
    await measure(width);
    const { data } = await cdp("Page.captureScreenshot", { format: "png", captureBeyondViewport: fullPage });
    await writeFile(join(artifacts, `${name}.png`), Buffer.from(data, "base64"));
}

async function holdRequests(pattern, predicate) {
    intercept = { predicate, paused: [] };
    await cdp("Fetch.enable", { patterns: [{ urlPattern: pattern }] });
    return intercept.paused;
}

async function releaseRequests(ids) {
    for (const requestId of ids) {
        // A switched-away read can already be cancelled by the browser.
        await cdp("Fetch.continueRequest", { requestId }).catch(error => {
            if (!/Invalid InterceptionId/.test(error.message)) throw error;
        });
    }
    await cdp("Fetch.disable");
    intercept = undefined;
}

async function seedExistingBooking(database, roomId, userId, start, end) {
    const ticks = value => String(BigInt(Date.parse(value)) * 10_000n + 621_355_968_000_000_000n);
    const { child, output } = startProcess("python3", ["-c", `
import sqlite3, sys
with sqlite3.connect(sys.argv[1]) as db:
    db.execute(
        "INSERT INTO BookingRecord (Id, RoomId, OwnerId, StartUtcTicks, EndUtcTicks) VALUES (?, ?, ?, ?, ?)",
        sys.argv[2:5] + [int(value) for value in sys.argv[5:7]]
    )
`, database, randomUUID().toUpperCase(), roomId.toUpperCase(), userId.toUpperCase(), ticks(start), ticks(end)]);
    const [code] = await once(child, "close");
    assert.equal(code, 0, output.join(""));
}

try {
    const port = await localPort();
    const database = join(artifacts, "room-ural.sqlite");
    const uralZone = "Asia/Yekaterinburg";
    let api = await startApi(database, uralZone, port);
    await connect();
    await cdp("Emulation.setTimezoneOverride", { timezoneId: "UTC" });
    await navigate(api.url);
    await waitVisible(".room-card");
    await waitFor(() => evaluate('!document.querySelector("#current-user").disabled'), "users loaded");
    const student = await selectRole("Студент");
    const actualRooms = await json("/rooms");
    await waitCount(".room-card", actualRooms.length);
    for (const item of actualRooms) {
        await contains(`.room-card:has(a[href="#rooms/${item.id}"])`, `Вместимость: ${item.capacity}`);
    }
    for (const width of [1440, 1024, 768, 390]) await measure(width);
    await screenshot("desktop-catalog", 1440);
    await openFirstRoom();
    const roomId = (await evaluate("location.hash")).split("/")[1];
    const initialDate = await evaluate(dom("#schedule-date", ".value"));
    assert.equal(initialDate, (await json(`/rooms/${roomId}/schedule`)).date);
    const monday = nextMonday(initialDate);
    await chooseDate(monday);
    console.log("A launch, catalog, user selection and schedule");

    await click("#schedule-list button.free");
    assert.equal(await evaluate(dom("#create-start", ".value")), "08:00");
    await click("#create-submit");
    await contains("#notice", "Бронирование создано");
    await contains(".interval.busy", "08:00–09:00");
    await page("bookings");
    await contains(".booking-card", "08:00–09:00");
    const [original] = await json("/bookings", student);
    console.log("B booking through a free slot and list refresh");

    await click(".booking-card .card-actions button:first-child");
    await waitVisible("#move-dialog[open]");
    await cdp("Input.dispatchKeyEvent", { type: "keyDown", key: "Escape", code: "Escape", windowsVirtualKeyCode: 27 });
    await waitFor(async () => !(await visible("#move-dialog")), "Escape closes move dialog");
    await waitFor(() => evaluate('document.activeElement.textContent === "Перенести"'), "focus restored");
    await click(".booking-card .card-actions button:first-child");
    assert.equal(await evaluate(dom("#move-start", ".value")), "08:00");
    await setValue("#move-start", "09:00");
    await setValue("#move-end", "10:00");
    await click("#move-form button[type=submit]");
    await contains(".booking-card", "09:00–10:00");
    assert.equal((await json("/bookings", student))[0].id, original.id);
    await click(".booking-card .card-actions button:last-child");
    await contains("#cancel-summary", "09:00–10:00");
    await click("#cancel-form button[type=submit]");
    await contains("#notice", "Бронирование отменено");
    await contains("#bookings-list", "пока нет бронирований");
    const deletion = requests.find(request => request.method === "DELETE");
    await waitFor(() => responses.get(deletion.id) === 204, "204 response");
    await openFirstRoom();
    await chooseDate(monday);
    assert.equal(await count(".interval.busy"), 0);
    await contains(".interval.free", "08:00–22:00");
    console.log("C move with same ID, Escape/focus, delete 204, and freed slot");

    await post("10:00", "11:00", "Бронирование создано", 201);
    const schedulesBefore = requests.filter(request => request.url.includes("/schedule?")).length;
    await post("10:30", "11:30", "Конфликт бронирований", 409);
    await waitFor(() => requests.filter(request => request.url.includes("/schedule?")).length > schedulesBefore,
        "schedule refreshed after conflict");
    const teacher = await selectRole("Преподаватель");
    assert.equal(await evaluate(dom("#create-start", ".value")), "");
    await post("10:00", "11:00", "Бронирование создано", 201);
    await selectRole("Студент");
    await page("bookings");
    await contains("#bookings-list", "пока нет бронирований");
    await page("notifications");
    await contains(".notification-card", "Бронирование вытеснено");
    await contains(".notification-card", "10:00–11:00");
    assert.deepEqual(await json("/bookings", student), []);
    const [savedNotice] = await json("/notifications", student);
    assert.equal(savedNotice.reason, "DisplacedByHigherPriority");
    console.log("D real conflict, role switch, displacement and persisted notification");

    await openFirstRoom();
    await chooseDate(monday);
    await click('#create-form input[name="repeat"]');
    await setValue("#create-weeks", "3");
    await post("12:00", "13:00", "Создано бронирований: 3", 201);
    assert.equal((await json("/bookings", student)).length, 3);
    await click('#create-form input[name="repeat"]');
    await setValue("#create-weeks", "53");
    await post("14:00", "15:00", "от 1 до 52");
    // A different, future initial week with an existing booking in week two.
    const seriesDate = dateAfter(monday, 1);
    await chooseDate(dateAfter(seriesDate, 7));
    await post("15:00", "16:00", "Бронирование создано", 201);
    const beforeConflict = await json("/bookings", student);
    await chooseDate(seriesDate);
    await click('#create-form input[name="repeat"]');
    await setValue("#create-weeks", "3");
    await post("15:00", "16:00", "Конфликт бронирований", 409);
    assert.deepEqual(await json("/bookings", student), beforeConflict);
    console.log("E weekly series, invalid length, and atomic failure on week two");

    await chooseDate(dateAfter(initialDate, -1));
    await post("10:00", "11:00", "прошедшее время", 422);
    await chooseDate(monday);
    await post("14:00", "18:00", "больше трёх часов", 422);
    await post("07:00", "08:00", "с 08:00 до 22:00", 422);
    await post("18:00", "17:00", "позже времени начала");
    await chooseDate(dateAfter(monday, 5));
    await post("10:00", "11:00", "в будние дни", 422);
    console.log("F past, duration, working hours, interval order and weekend");

    await stopProcess(api);
    api = await startApi(database, uralZone, port);
    await navigate(api.url);
    await waitVisible(".room-card");
    await waitFor(() => evaluate('!document.querySelector("#current-user").disabled'), "persisted user loaded");
    assert.equal(await evaluate(dom("#current-user", ".value")), student);
    await page("bookings");
    await waitCount(".booking-card", beforeConflict.length);
    assert.deepEqual(await json("/bookings", student), beforeConflict);
    assert.equal(await count(".card-actions button svg"), 0);
    assert.equal(await evaluate(`[...document.querySelectorAll(".card-actions")].every(row => {
        const [first, second] = row.children;
        return first.offsetHeight === second.offsetHeight && first.offsetWidth === second.offsetWidth;
    })`), true);
    for (const width of [1440, 1024, 768, 390]) await measure(width);
    await screenshot("desktop-bookings", 1440);
    await screenshot("mobile-bookings", 390);
    await click(".booking-card .card-actions button:first-child");
    await screenshot("mobile-move-dialog", 390, false);
    await click("#move-form [data-close]");
    await page("notifications");
    await contains(".notification-card", "10:00–11:00");
    assert.equal((await json("/notifications", student))[0].id, savedNotice.id);
    for (const width of [1440, 1024, 768, 390]) await measure(width);
    await screenshot("desktop-notifications", 1440);
    await screenshot("mobile-notifications", 390);
    await openFirstRoom();
    await chooseDate(monday);
    for (const width of [1440, 1024, 768, 390]) await measure(width);
    await screenshot("desktop-schedule", 1440);
    await screenshot("mobile-schedule", 390);
    await page("rooms");
    await waitVisible(".room-card");
    await screenshot("mobile-catalog", 390);
    console.log("G API restart, same booking and notification IDs, four viewport widths validated");

    await openFirstRoom();
    for (const [index, zone] of ["UTC", uralZone, "America/New_York"].entries()) {
        await cdp("Emulation.setTimezoneOverride", { timezoneId: zone });
        await navigate(api.url);
        await waitVisible(".room-card");
        await waitFor(() => evaluate('!document.querySelector("#current-user").disabled'), "users loaded");
        await openFirstRoom();
        assert.equal(await evaluate(dom("#schedule-date", ".value")), initialDate);
        await chooseDate(monday);
        await contains("#schedule-list", "10:00–11:00");
        await post("16:00", "17:00", index === 0 ? "Бронирование создано" : "Конфликт бронирований", index === 0 ? 201 : 409);
        assert.equal(JSON.parse(lastPost().postData).start, `${monday}T11:00:00.000Z`);
        assert.equal(JSON.parse(lastPost().postData).end, `${monday}T12:00:00.000Z`);
    }

    const nyDatabase = join(artifacts, "room-new-york.sqlite");
    const ny = await startApi(nyDatabase, "America/New_York", await localPort());
    await cdp("Emulation.setTimezoneOverride", { timezoneId: "UTC" });
    await navigate(ny.url);
    await waitVisible(".room-card");
    await waitFor(() => evaluate('!document.querySelector("#current-user").disabled'), "users loaded in New York instance");
    const nyTeacher = await selectRole("Преподаватель");
    await openFirstRoom();
    const nyToday = await evaluate(dom("#schedule-date", ".value"));
    assert.equal(nyToday, (await json(`/rooms/${roomId}/schedule`)).date);
    const spring = year => {
        const march1 = new Date(Date.UTC(year, 2, 1)).getUTCDay();
        return `${year}-03-${String(8 + (7 - march1) % 7).padStart(2, "0")}`;
    };
    const nextSpring = spring(Number(nyToday.slice(0, 4)) + 1);
    const november1 = new Date(`${nextSpring.slice(0, 4)}-11-01T12:00:00Z`);
    const fall = dateAfter(november1.toISOString().split("T")[0], (7 - november1.getUTCDay()) % 7);
    await chooseDate(dateAfter(nextSpring, -7));
    await post("10:00", "11:00", "Бронирование создано", 201);
    assert.match(JSON.parse(lastPost().postData).start, /T15:00:00.000Z$/);
    await click('#create-form input[name="repeat"]');
    await setValue("#create-weeks", "2");
    await post("12:00", "13:00", "Создано бронирований: 2", 201);
    assert.deepEqual((await json("/bookings", nyTeacher)).filter(item => /T1[67]:00:00Z$/.test(item.start))
        .map(item => item.start), [`${dateAfter(nextSpring, -7)}T17:00:00Z`, `${nextSpring}T16:00:00Z`]);
    await chooseDate(nextSpring);
    await post("10:00", "11:00", "Бронирование создано", 201);
    assert.match(JSON.parse(lastPost().postData).start, /T14:00:00.000Z$/);
    await post("02:30", "03:30", "не существует");
    await click("#next-day");
    assert.equal(await evaluate(dom("#schedule-date", ".value")), dateAfter(nextSpring, 1));
    await click("#previous-day");
    assert.equal(await evaluate(dom("#schedule-date", ".value")), nextSpring);
    await chooseDate(fall);
    await post("01:30", "02:30", "неоднозначно");
    await click("#previous-day");
    assert.equal(await evaluate(dom("#schedule-date", ".value")), dateAfter(fall, -1));
    // Only fixture setup accesses SQLite directly. The browser reads the legacy records through GET /schedule.
    const firstLegacyDay = dateAfter(nextSpring, 1);
    const secondLegacyDay = dateAfter(firstLegacyDay, 1);
    const thirdLegacyDay = dateAfter(secondLegacyDay, 1);
    await seedExistingBooking(nyDatabase, roomId, nyTeacher, `${secondLegacyDay}T01:30:00Z`, `${secondLegacyDay}T12:30:00Z`);
    await seedExistingBooking(nyDatabase, roomId, nyTeacher, `${thirdLegacyDay}T02:30:00Z`, `${thirdLegacyDay}T04:00:00Z`);
    await chooseDate(firstLegacyDay);
    await contains(".interval.busy", "21:30");
    await contains(".interval.busy", "08:30");
    await chooseDate(secondLegacyDay);
    await contains(".interval.busy", "21:30");
    await contains("#schedule-list", "22:30");
    await chooseDate(thirdLegacyDay);
    assert.equal(await count(".interval.busy"), 0);
    console.log("H three Chrome time zones, same UTC payloads, New York seasonal offset and local-time rejection");

    await navigate(api.url);
    await waitVisible(".room-card");
    await waitFor(() => evaluate('!document.querySelector("#current-user").disabled'), "users loaded");
    await openFirstRoom();
    await chooseDate(monday);
    await cdp("Network.emulateNetworkConditions", { offline: true, latency: 0, downloadThroughput: 0, uploadThroughput: 0 });
    await post("18:00", "19:00", "Нет соединения", null);
    await setValue("#schedule-date", dateAfter(monday, 1));
    await contains("#schedule-list", "Нет соединения");
    await screenshot("desktop-read-error", 1440);
    await cdp("Network.emulateNetworkConditions", { offline: false, latency: 0, downloadThroughput: -1, uploadThroughput: -1 });
    await click("#schedule-list button");
    await waitVisible(".interval");

    const lock = startProcess("python3", ["-u", "-c",
        "import sqlite3,sys; db=sqlite3.connect(sys.argv[1]); db.execute('BEGIN IMMEDIATE'); print('LOCKED'); sys.stdin.readline(); db.rollback()",
        database]);
    await waitFor(() => lock.output.join("").includes("LOCKED"), "real SQLite write lock");
    const beforeBusy = requests.filter(request => request.method === "POST").length;
    await post("18:00", "19:00", "Хранилище временно недоступно", 503);
    assert.match(await text("#create-error"), /вручную/);
    lock.child.stdin.end("\n");
    await once(lock.child, "close");
    assert.equal(requests.filter(request => request.method === "POST").length, beforeBusy + 1);
    assert.equal(await evaluate(dom("#create-start", ".value")), "18:00");

    const postPaused = await holdRequests("*/rooms/*/bookings", request => request.method === "POST");
    await click("#create-submit");
    await waitFor(() => postPaused.length === 1, "POST paused while form is pending");
    assert.equal(await evaluate(dom("#create-submit", ".disabled")), true);
    assert.equal(await evaluate(dom("#current-user", ".disabled")), true);
    await submit("#create-form");
    assert.equal(postPaused.length, 1);
    await releaseRequests(postPaused);
    await contains("#notice", "Бронирование создано");

    const datesPaused = await holdRequests("*/schedule?*", request => request.url.includes(`date=${monday}`));
    await setValue("#schedule-date", monday);
    await waitFor(() => datesPaused.length === 1, "old schedule paused");
    await screenshot("desktop-schedule-loading", 1440);
    await chooseDate(dateAfter(monday, 1));
    await contains("#schedule-list", "18:00–19:00");
    await releaseRequests(datesPaused);
    assert.match(await text("#schedule-list"), /18:00–19:00/);
    assert.doesNotMatch(await text("#schedule-list"), /10:00–11:00/);

    await page("bookings");
    await contains("#bookings-list", "12:00–13:00");
    const personalPaused = await holdRequests("*/bookings", request =>
        request.method === "GET" && Object.entries(request.headers).some(([key, value]) =>
            key.toLowerCase() === "x-user-id" && value === teacher));
    await selectRole("Преподаватель");
    await waitFor(() => personalPaused.length === 1, "teacher list paused");
    assert.doesNotMatch(await text("#bookings-list"), /12:00–13:00/);
    await selectRole("Студент");
    await contains("#bookings-list", "12:00–13:00");
    await releaseRequests(personalPaused);
    await page("notifications");
    await contains(".notification-card", "Бронирование вытеснено");
    await selectRole("Преподаватель");
    await contains("#notifications-list", "Уведомлений пока нет");
    assert.equal(await count(".notification-card"), 0);
    assert.deepEqual(errors, []);
    console.log("I offline recovery, real SQLite 503, duplicate submit, stale dates/users, and no uncaught browser errors");
} finally {
    ws?.close();
    await Promise.all([...children].map(child => stopProcess({ child })));
}
