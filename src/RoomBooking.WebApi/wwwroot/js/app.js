import { api } from "./api.js";
import { createUniversityTime, shiftDate } from "./time.js";

const byId = id => document.getElementById(id);
const userPicker = byId("current-user");
const scheduleDate = byId("schedule-date");
const createForm = byId("create-form");
const moveForm = byId("move-form");
const cancelForm = byId("cancel-form");
const roles = { Student: "Студент", Teacher: "Преподаватель" };
const views = ["rooms", "schedule", "bookings", "notifications"];
const reads = new Map();
const maxScheduleDate = "9999-12-30";
const storageKey = "roomBooking.userId";

let universityTime;
let section = "rooms";
let rooms = [];
let users = [];
let usersState = "loading";
let userId;
let room;
let date;
let formVersion = 0;
let writing = false;
let dialogBooking;

function element(tag, className, content) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (content !== undefined) node.textContent = content;
    return node;
}

function iconTile(name, variant = "") {
    const tile = element("span", `icon-tile ${variant}`);
    const namespace = "http://www.w3.org/2000/svg";
    const icon = document.createElementNS(namespace, "svg");
    const use = document.createElementNS(namespace, "use");
    icon.setAttribute("class", "icon");
    icon.setAttribute("aria-hidden", "true");
    use.setAttribute("href", `#icon-${name}`);
    icon.append(use);
    tile.append(icon);
    return tile;
}

function button(label, variant = "", action) {
    const node = element("button", `button ${variant}`, label);
    node.type = "button";
    node.addEventListener("click", action);
    return node;
}

function showMessage(id, message) {
    byId(id).textContent = message ?? "";
}

function showState(target, { title, message, action, loading = false }) {
    const notice = element("div", target.id === "schedule-list" ? "state inline-state" : "card state");
    notice.setAttribute("role", "status");
    if (title) notice.append(element("h2", "", title));
    notice.append(element("p", "", message));
    if (action) notice.append(action);
    target.setAttribute("aria-busy", String(loading));
    target.replaceChildren(notice);
}

function stopRead(key) {
    reads.get(key)?.abort();
    reads.delete(key);
}

async function load(key, target, fetchData, render, retry) {
    stopRead(key);
    const controller = new AbortController();
    reads.set(key, controller);
    showState(target, { message: "Загрузка…", loading: true });

    try {
        const data = await fetchData(controller.signal);
        if (reads.get(key) !== controller) return;
        render(data);
    } catch (error) {
        if (reads.get(key) !== controller) return;
        showState(target, {
            title: "Не удалось загрузить данные",
            message: error.message,
            action: button("Повторить", "", retry)
        });
    } finally {
        if (reads.get(key) === controller) {
            reads.delete(key);
            target.setAttribute("aria-busy", "false");
        }
    }
}

function cardDetails(icon, title, ...lines) {
    const details = element("div", "card-details");
    const text = element("div");
    text.append(element("h2", "", title), ...lines);
    details.append(iconTile(icon), text);
    return details;
}

function roomsLink() {
    const link = element("a", "button primary", "Перейти к аудиториям");
    link.href = "#rooms";
    return link;
}

function renderRooms(items) {
    const target = byId("rooms-list");
    if (items.length === 0) {
        showState(target, { title: "Аудиторий пока нет", message: "Обновите каталог позже.", action: button("Обновить", "", loadRooms) });
        return;
    }

    target.replaceChildren(...items.map(item => {
        const card = element("article", "card room-card");
        const link = element("a", "button primary", "Открыть расписание");
        link.href = `#rooms/${item.id}`;
        link.setAttribute("aria-label", `Открыть расписание: ${item.name}`);
        card.append(cardDetails("room", item.name, element("p", "", `Вместимость: ${item.capacity}`)), link);
        return card;
    }));
}

async function loadRooms() {
    return load("rooms", byId("rooms-list"), api.rooms, items => {
        rooms = items;
        renderRooms(items);
        const requestedRoom = roomFromHash();
        if (requestedRoom) route();
        else if (requestedRoomId()) {
            showState(byId("rooms-list"), {
                title: "Аудитория не найдена",
                message: "Проверьте ссылку или откройте каталог.",
                action: roomsLink()
            });
        }
    }, loadRooms);
}

function bookingDate(booking) {
    if (universityTime.localInput(booking.start).date === universityTime.localInput(booking.end).date) {
        return universityTime.formatDate(booking.start);
    }
    return "";
}

function bookingDescription(booking) {
    return [booking.roomName, bookingDate(booking), universityTime.formatRange(booking.start, booking.end)]
        .filter(Boolean).join("\n");
}

function renderBookings(items) {
    const target = byId("bookings-list");
    if (items.length === 0) {
        showState(target, {
            title: "У вас пока нет бронирований",
            message: "Выберите аудиторию и подходящее время.",
            action: roomsLink()
        });
        return;
    }

    target.replaceChildren(...items.map(item => {
        const card = element("article", "card booking-card");
        const actions = element("div", "card-actions");
        actions.append(
            button("Перенести", "", () => openDialog("move", item)),
            button("Отменить", "danger", () => openDialog("cancel", item))
        );
        for (const action of actions.children) action.disabled = writing;
        const description = [];
        const day = bookingDate(item);
        if (day) description.push(element("p", "", day));
        description.push(element("p", "booking-time", universityTime.formatRange(item.start, item.end)));
        card.append(cardDetails("calendar", item.roomName, ...description), actions);
        return card;
    }));
}

function renderNotifications(items) {
    const target = byId("notifications-list");
    if (items.length === 0) {
        showState(target, { title: "Уведомлений пока нет", message: "Здесь появятся сообщения о вытеснении ваших бронирований." });
        return;
    }

    // The API orders notifications by creation time, newest first.
    target.replaceChildren(...items.map(item => {
        const card = element("article", "card notification-card");
        const details = element("div");
        const sent = element("time", "", `Получено ${universityTime.formatDateTime(item.createdAt)}`);
        sent.dateTime = item.createdAt;
        const day = bookingDate(item);
        details.append(
            element("h2", "", "Бронирование вытеснено"),
            element("p", "", "Интервал забронирован пользователем с более высоким приоритетом."),
            element("p", "notification-booking", [item.roomName, day, universityTime.formatRange(item.start, item.end)].filter(Boolean).join(" · ")),
            sent
        );
        card.append(iconTile("bell", "warning"), details);
        return card;
    }));
}

function loadPersonal(key) {
    const target = byId(`${key}-list`);
    const retry = () => loadPersonal(key);
    const chosen = userId;
    if (!chosen) {
        stopRead(key);
        const states = {
            loading: { message: "Загружаем пользователей…", loading: true },
            error: { title: "Список пользователей недоступен", message: "Загрузите список и выберите пользователя.", action: button("Повторить", "", loadUsers) },
            ready: { title: "Нет пользователей", message: "В системе пока нет пользователей для демонстрации.", action: button("Обновить", "", loadUsers) }
        };
        showState(target, states[usersState]);
        return;
    }

    return load(key, target, signal => api[key](chosen, signal),
        key === "bookings" ? renderBookings : renderNotifications, retry);
}

function refreshPersonal() {
    loadPersonal("bookings");
    loadPersonal("notifications");
}

function readRememberedUser() {
    try {
        return localStorage.getItem(storageKey);
    } catch {
        return null;
    }
}

function rememberUser(id) {
    try {
        if (id) localStorage.setItem(storageKey, id);
        else localStorage.removeItem(storageKey);
    } catch {
        // The current selection is usable even if browser storage is disabled.
    }
}

async function loadUsers() {
    if (usersState === "loading" && userPicker.getAttribute("aria-busy") === "true") return;
    usersState = "loading";
    userPicker.setAttribute("aria-busy", "true");
    userPicker.replaceChildren(new Option("Загрузка пользователей…", ""));
    syncControls();
    refreshPersonal();
    try {
        users = await api.users();
        usersState = "ready";
        const stored = readRememberedUser();
        const selected = users.find(user => user.id === stored) ?? users[0];
        userPicker.replaceChildren(...users.map(user => new Option(
            user.name === roles[user.role] ? user.name : `${user.name} · ${roles[user.role]}`, user.id
        )));
        if (selected) userPicker.value = selected.id;
        else userPicker.add(new Option("Нет пользователей", ""));
        switchUser(selected?.id);
    } catch {
        usersState = "error";
        userPicker.replaceChildren(new Option("Пользователи недоступны", ""), new Option("Повторить загрузку", "retry"));
        switchUser(undefined);
    } finally {
        userPicker.setAttribute("aria-busy", "false");
        syncControls();
    }
}

function switchUser(id) {
    userId = id;
    if (usersState === "ready") rememberUser(id);
    for (const dialog of document.querySelectorAll("dialog[open]")) dialog.close();
    dialogBooking = undefined;
    showMessage("notice");
    showMessage("operation-error");
    resetCreateForm();
    refreshPersonal();
}

userPicker.addEventListener("change", () => {
    if (writing) {
        userPicker.value = userId;
        return;
    }
    if (userPicker.value === "retry") loadUsers();
    else if (users.some(user => user.id === userPicker.value)) switchUser(userPicker.value);
});

function pickSlot(start, end) {
    const roundedStart = Math.ceil(start / 60_000) * 60_000;
    const suggestedEnd = Math.min(roundedStart + 60 * 60_000, Math.floor(end / 60_000) * 60_000);
    if (roundedStart >= suggestedEnd || writing || !userId) return;

    createForm.elements.start.value = universityTime.localInput(roundedStart).time;
    createForm.elements.end.value = universityTime.localInput(suggestedEnd).time;
    showMessage("create-error");
    createForm.elements.start.focus();
}

function renderSchedule(data) {
    const target = byId("schedule-list");
    const work = data.freeSlots.length ? universityTime.workingPeriod(data.date) : null;
    const freeSlots = work ? data.freeSlots.map(slot => ({
        start: Math.max(Date.parse(slot.start), work.start),
        end: Math.min(Date.parse(slot.end), work.end)
    })).filter(slot => slot.start < slot.end) : [];
    const intervals = [
        ...freeSlots.map(slot => ({ ...slot, free: true })),
        ...data.bookings.map(item => ({
            start: Date.parse(item.start), end: Date.parse(item.end), owner: item.userName, free: false
        }))
    ].sort((left, right) => left.start - right.start);

    if (intervals.length === 0) {
        showState(target, { title: "Нет интервалов", message: "На выбранную дату нет интервалов для отображения." });
        return;
    }

    const list = element("ul", "intervals");
    for (const interval of intervals) {
        const item = element("li");
        const range = universityTime.formatRange(interval.start, interval.end);
        const canFill = interval.free
            && Math.floor(interval.end / 60_000) > Math.ceil(interval.start / 60_000);
        const intervalNode = element(canFill ? "button" : "div", `interval ${interval.free ? "free" : "busy"}`);
        if (canFill) {
            intervalNode.type = "button";
            intervalNode.dataset.fillSlot = "";
            intervalNode.disabled = writing || !userId;
            intervalNode.setAttribute("aria-label", `Выбрать свободный интервал ${range}`);
            intervalNode.addEventListener("click", () => pickSlot(interval.start, interval.end));
        }
        intervalNode.append(element("span", "interval-time", range), element("span", "", interval.free ? "Свободно" : "Занято"));
        if (!interval.free) intervalNode.append(element("span", "interval-note", interval.owner));
        item.append(intervalNode);
        list.append(item);
    }

    target.replaceChildren(list, element("p", "intervals-hint", "Свободные интервалы показаны в рабочих часах. Возможность бронирования проверяет сервер."));
}

function loadSchedule() {
    const roomId = room?.id;
    const selectedDate = date;
    if (section === "schedule" && roomId && selectedDate) {
        return load("schedule", byId("schedule-list"),
            signal => api.schedule(roomId, selectedDate, signal), renderSchedule, loadSchedule);
    }
}

function resetCreateForm() {
    formVersion++;
    createForm.reset();
    createForm.elements.date.value = date ?? "";
    showMessage("create-error");
    syncControls();
}

function syncControls() {
    userPicker.disabled = writing || usersState === "loading" || (usersState === "ready" && !users.length);
    byId("create-fields").disabled = writing || !userId || !date;
    byId("create-submit").disabled = writing || !userId || !date;
    byId("create-user-hint").hidden = Boolean(userId);
    byId("refresh-notifications").disabled = !userId;
    const repeats = createForm.elements.repeat.checked;
    byId("weeks-field").hidden = !repeats;
    createForm.elements.weeks.disabled = !repeats;
    for (const slot of document.querySelectorAll("[data-fill-slot]")) slot.disabled = writing || !userId;
    for (const action of document.querySelectorAll(".card-actions button")) action.disabled = writing;
}

function selectDate(value) {
    if (date === value) return;
    date = value;
    scheduleDate.value = value ?? "";
    byId("previous-day").disabled = !date || date === "0001-01-01";
    byId("next-day").disabled = !date || date === maxScheduleDate;
    resetCreateForm();
    if (date) loadSchedule();
    else {
        stopRead("schedule");
        showState(byId("schedule-list"), { message: "Выберите корректную дату расписания." });
    }
}

scheduleDate.addEventListener("change", () => {
    selectDate(scheduleDate.validity.valid ? scheduleDate.value : null);
});
byId("previous-day").addEventListener("click", () => selectDate(shiftDate(date, -1)));
byId("next-day").addEventListener("click", () => selectDate(shiftDate(date, 1)));
createForm.elements.repeat.addEventListener("change", syncControls);
byId("refresh-notifications").addEventListener("click", () => loadPersonal("notifications"));

function requestedRoomId() {
    return location.hash.startsWith("#rooms/") ? location.hash.slice(7) : "";
}

function roomFromHash() {
    return rooms.find(item => item.id === requestedRoomId());
}

function showSection(next, focus) {
    section = next;
    for (const view of views) byId(`${view}-view`).hidden = view !== section;
    for (const link of document.querySelectorAll("[data-section]")) {
        if (link.dataset.section === (section === "schedule" ? "rooms" : section)) {
            link.setAttribute("aria-current", "page");
        } else link.removeAttribute("aria-current");
    }
    if (focus) byId(`${section}-title`).focus();
}

function route(focus = true) {
    if (!universityTime || location.hash === "#content") return;
    const roomMatch = roomFromHash();
    const requested = location.hash.slice(1);
    if (roomMatch) {
        if (section === "schedule" && room?.id === roomMatch.id) return;
        room = roomMatch;
        byId("schedule-title").textContent = room.name;
        showSection("schedule", focus);
        date = undefined;
        selectDate(universityTime.today());
        return;
    }

    stopRead("schedule");
    room = undefined;
    showSection(["bookings", "notifications"].includes(requested) ? requested : "rooms", focus);
    if (section === "rooms") loadRooms();
    else loadPersonal(section);
}

function readRange(form, original) {
    const fields = form.elements;
    const date = fields.date.value;
    let start = universityTime.toUtc(date, fields.start.value);
    let end = universityTime.toUtc(date, fields.end.value);
    if (original) {
        // Keep the actual endpoints (including subsecond precision) for unchanged,
        // unambiguous local fields of an existing booking.
        const oldStart = universityTime.localInput(original.start);
        const oldEnd = universityTime.localInput(original.end);
        const withSeconds = value => value.length === 5 ? `${value}:00` : value;
        if (date === oldStart.date && withSeconds(fields.start.value) === withSeconds(oldStart.time)) start = original.start;
        if (date === oldEnd.date && withSeconds(fields.end.value) === withSeconds(oldEnd.time)) end = original.end;
    }
    const padded = iso => iso.replace(/(?:\.(\d+))?Z$/, (_, fraction) => `.${(fraction ?? "").padEnd(7, "0")}Z`);
    if (padded(start) >= padded(end)) throw new Error("Время окончания должно быть позже времени начала.");
    return { start, end };
}

async function write(form, perform, success, showError) {
    const submit = form.querySelector("[type='submit']");
    const label = submit.textContent;
    writing = true;
    submit.textContent = "Выполняется…";
    if (form !== createForm) {
        for (const control of form.querySelectorAll("fieldset, button")) control.disabled = true;
    }
    syncControls();
    try {
        success(await perform());
        loadSchedule();
        refreshPersonal();
    } catch (error) {
        showError(error.message);
        if (error.status === 409) loadSchedule();
    } finally {
        writing = false;
        submit.textContent = label;
        if (form !== createForm) {
            for (const control of form.querySelectorAll("fieldset, button")) control.disabled = false;
        }
        syncControls();
    }
}

createForm.addEventListener("submit", event => {
    event.preventDefault();
    if (writing || !userId || section !== "schedule" || !date) return;
    const author = userId;
    const roomId = room.id;
    const version = formVersion;
    const report = message => {
        if (section === "schedule" && formVersion === version) showMessage("create-error", message);
        else showMessage("operation-error", message);
    };
    showMessage("notice");
    showMessage("operation-error");
    report();
    let body;
    try {
        body = readRange(createForm);
        if (createForm.elements.repeat.checked) {
            const weeks = createForm.elements.weeks.valueAsNumber;
            if (!Number.isInteger(weeks) || weeks < 1 || weeks > 52) {
                throw new Error("Укажите целое количество недель от 1 до 52.");
            }
            body.weeks = weeks;
        }
    } catch (error) {
        report(error.message);
        return;
    }

    write(createForm, () => api.create(roomId, author, body), created => {
        if (section === "schedule" && formVersion === version) resetCreateForm();
        showMessage("notice", created.length === 1 ? "Бронирование создано." : `Создано бронирований: ${created.length}.`);
    }, report);
});

function openDialog(kind, booking) {
    if (writing || !userId) return;
    dialogBooking = { booking, author: userId };
    const form = kind === "move" ? moveForm : cancelForm;
    form.reset();
    showMessage(`${kind}-error`);
    byId(`${kind}-summary`).textContent = bookingDescription(booking);
    const dialog = byId(`${kind}-dialog`);
    if (kind === "move") {
        const start = universityTime.localInput(booking.start);
        form.elements.date.value = start.date;
        form.elements.start.value = start.time;
        form.elements.end.value = universityTime.localInput(booking.end).time;
    }
    dialog.showModal();
    (kind === "move" ? form.elements.date : form.querySelector("[data-close]")).focus();
}

function submitDialog(kind, form, perform, confirmation) {
    form.addEventListener("submit", event => {
        event.preventDefault();
        if (writing || !dialogBooking || dialogBooking.author !== userId) return;
        showMessage("notice");
        showMessage("operation-error");
        showMessage(`${kind}-error`);
        const active = dialogBooking;
        let body;
        try {
            if (kind === "move") body = readRange(form, active.booking);
        } catch (error) {
            showMessage(`${kind}-error`, error.message);
            return;
        }
        write(form, () => perform(active, body), () => {
            byId(`${kind}-dialog`).close();
            byId("bookings-title").focus();
            showMessage("notice", confirmation);
        }, message => showMessage(`${kind}-error`, message));
    });

    const dialog = byId(`${kind}-dialog`);
    dialog.addEventListener("cancel", event => {
        if (writing) event.preventDefault();
    });
    dialog.addEventListener("close", () => {
        if (!dialog.open) dialogBooking = undefined;
    });
    form.querySelector("[data-close]").addEventListener("click", () => dialog.close());
}

submitDialog("move", moveForm, ({ booking, author }, body) => api.move(booking.roomId, booking.id, author, body),
    "Бронирование перенесено.");
submitDialog("cancel", cancelForm, ({ booking, author }) => api.cancel(booking.roomId, booking.id, author),
    "Бронирование отменено.");

async function start() {
    const startup = byId("startup");
    try {
        const { universityTimeZone } = await api.configuration();
        universityTime = createUniversityTime(universityTimeZone);
        for (const view of ["schedule", "bookings", "notifications"]) {
            byId(`${view}-zone`).textContent = `Время университета · ${universityTimeZone}`;
        }
        startup.hidden = true;
        route(false);
        loadUsers();
    } catch (error) {
        startup.replaceChildren(
            element("p", "", error.message),
            button("Повторить", "", () => {
                startup.textContent = "Загружаем настройки университета…";
                start();
            })
        );
    }
}

window.addEventListener("hashchange", () => route());
start();
