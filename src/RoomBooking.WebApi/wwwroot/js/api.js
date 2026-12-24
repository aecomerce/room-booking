const errorMessages = {
    InvalidRequest: "Сервер не смог принять запрос. Проверьте введённые данные.",
    InvalidDate: "Выберите корректную дату расписания.",
    InvalidUserId: "Выберите пользователя из списка.",
    InvalidTimeRange: "Время окончания должно быть позже времени начала.",
    InvalidWeeks: "Укажите целое количество недель от 1 до 52 в пределах календаря.",
    NotOwner: "Перенести или отменить бронирование может только его владелец.",
    RoomNotFound: "Аудитория не найдена. Вернитесь в каталог и обновите список.",
    BookingNotFound: "Бронирование не найдено. Обновите список бронирований.",
    UserNotFound: "Пользователь не найден. Перезагрузите страницу и выберите пользователя из списка.",
    Overlap: "Конфликт бронирований. Это время занято бронью, которую нельзя вытеснить.",
    InPast: "Нельзя создать или перенести бронирование на прошедшее время.",
    TooLong: "Бронирование не может длиться больше трёх часов.",
    WeekendNotAllowed: "Студенты могут бронировать аудитории только в будние дни.",
    OutsideWorkingHours: "Выберите время в пределах одного дня с 08:00 до 22:00 по времени университета.",
    InvalidLocalTime: "Один из интервалов серии приходится на неоднозначное или несуществующее местное время.",
    BookingStorageBusy: "Хранилище временно недоступно. Повторите действие вручную через несколько секунд."
};

const unexpected = "Сервер вернул неожиданный ответ.";
const internal = "Не удалось выполнить запрос из-за ошибки на сервере.";

class ApiError extends Error {
    constructor(message, status) {
        super(message);
        this.status = status;
    }
}

async function request(path, validate, { method = "GET", userId, body, signal, status = 200 } = {}) {
    const headers = { Accept: "application/json" };
    if (userId !== undefined) headers["X-User-Id"] = userId;
    if (body !== undefined) headers["Content-Type"] = "application/json";

    const writing = method !== "GET";
    const verify = " Перед повтором проверьте расписание или личные бронирования.";
    let response;
    try {
        response = await fetch(path, {
            method, headers, signal, cache: "no-store",
            body: body === undefined ? undefined : JSON.stringify(body)
        });
    } catch (error) {
        if (signal?.aborted) throw error;
        throw new ApiError("Нет соединения с сервером. Проверьте подключение." + (writing ? verify : ""));
    }

    if (response.ok && response.status === 204 && status === 204) return;

    let data;
    try {
        data = await response.json();
    } catch (error) {
        if (signal?.aborted) throw error;
    }

    if (!response.ok) {
        const code = data?.code;
        let message;
        if (response.status === 503) message = errorMessages.BookingStorageBusy;
        else if (response.status === 409) message = errorMessages.Overlap;
        else if (typeof code === "string" && Object.hasOwn(errorMessages, code)) message = errorMessages[code];
        else message = response.status >= 500 ? internal + (writing ? verify : "") : unexpected;
        throw new ApiError(message, response.status);
    }

    if (response.status !== status || !validate?.(data)) {
        throw new ApiError(unexpected + (writing ? verify : ""), response.status);
    }
    return data;
}

const isText = value => typeof value === "string";
const isId = value => isText(value) && /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(value);
const isInstant = value => isText(value)
    && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?Z$/.test(value)
    && Number.isFinite(Date.parse(value));
const hasInterval = item => isInstant(item?.start) && isInstant(item.end);
const room = item => isId(item?.id) && isText(item.name) && Number.isInteger(item.capacity);
const user = item => isId(item?.id) && isText(item.name) && ["Student", "Teacher"].includes(item.role);
const booking = item => isId(item?.id) && isId(item.roomId) && isId(item.userId) && isText(item.userName) && hasInterval(item);
const activeBooking = item => isId(item?.id) && isId(item.roomId) && isText(item.roomName) && hasInterval(item);
const notification = item => isId(item?.id) && isId(item.displacedBookingId) && isId(item.roomId)
    && isText(item.roomName) && item.reason === "DisplacedByHigherPriority" && hasInterval(item) && isInstant(item.createdAt);
const listOf = validate => items => Array.isArray(items) && items.every(validate);
const roomPath = roomId => `rooms/${encodeURIComponent(roomId)}`;
const bookingPath = (roomId, bookingId) => `${roomPath(roomId)}/bookings/${encodeURIComponent(bookingId)}`;

export const api = {
    configuration: () => request("configuration", data => isText(data?.universityTimeZone) && data.universityTimeZone.length > 0),
    users: signal => request("users", listOf(user), { signal }),
    rooms: signal => request("rooms", listOf(room), { signal }),
    schedule: (roomId, date, signal) => request(
        `${roomPath(roomId)}/schedule?${new URLSearchParams({ date })}`,
        data => data?.roomId === roomId && data.date === date
            && listOf(booking)(data.bookings) && listOf(hasInterval)(data.freeSlots),
        { signal }
    ),
    bookings: (userId, signal) => request("bookings", listOf(activeBooking), { userId, signal }),
    notifications: (userId, signal) => request("notifications", listOf(notification), { userId, signal }),
    create: (roomId, userId, body) => request(`${roomPath(roomId)}/bookings`,
        data => listOf(booking)(data) && data.length === (body.weeks ?? 1)
            && data.every(item => item.roomId === roomId && item.userId === userId),
        { method: "POST", status: 201, userId, body }),
    move: (roomId, bookingId, userId, body) => request(bookingPath(roomId, bookingId),
        data => booking(data) && data.id === bookingId && data.roomId === roomId && data.userId === userId,
        { method: "PUT", userId, body }),
    cancel: (roomId, bookingId, userId) => request(bookingPath(roomId, bookingId), null,
        { method: "DELETE", status: 204, userId })
};
