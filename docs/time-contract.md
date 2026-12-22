# Контракт времени RoomBooking

Нормативные решения TD-01–TD-13 и критерии AC-TIME-01–27 определены
в [требованиях](requirements.md#единый-контракт-представления-времени).

## Запуск с новой SQLite-базой

На ветке `integration/final-mvp` имя файла по умолчанию — `roombooking-utc.db`.
Если API и консоль стартуют из разных рабочих каталогов, задайте обоим
один абсолютный путь к новому файлу. Пример для Bash и zsh.

```bash
utc_db="$(mktemp -d)/roombooking-utc.db"
ConnectionStrings__RoomBooking="Data Source=$utc_db" \
  dotnet run --project src/RoomBooking.WebApi --no-launch-profile --urls http://127.0.0.1:5080
```

В другом терминале используйте тот же абсолютный путь.

```bash
ROOMBOOKING_CONNECTION_STRING='Data Source=/absolute/path/roombooking-utc.db' \
  dotnet run --project src/RoomBooking.ConsoleClient
```

Оба приложения по умолчанию используют `Asia/Yekaterinburg`. Для другого
календаря задайте обоим одинаковый `University__TimeZoneId`. В API настройка
доступна также как `University:TimeZoneId`. При неверной IANA-зоне приложение
отказывает до инициализации SQLite.

SQLite хранит начала и окончания в столбцах `StartUtcTicks` и `EndUtcTicks`
типа `INTEGER`. Значение — тики UTC .NET, шаг 100 нс с 0001-01-01T00:00:00Z.
EF Core восстанавливает `DateTimeKind.Utc` без преобразования по зоне ОС.
При запуске проверяется наличие UTC-схемы. Если указать файл старой схемы,
приложение завершится с ошибкой до работы с бронированиями. Для прежних баз
действует решение TD-12. Перенос требует подтверждённой необходимости и отдельно
согласованного плана.

В консольном меню указана зона университета. Дата и время вводятся в ней.
Расписание, подтверждение брони и существующий вывод о вытеснении показывают
местное время. Неоднозначный или несуществующий местный ввод отклоняется
с сообщением. Журнал ошибок записывает отметки UTC.

## HTTP

Полный список маршрутов, включая свободные интервалы и личные списки,
приведён в [документации API](api.md).

`GET /configuration` по умолчанию возвращает
`{"universityTimeZone":"Asia/Yekaterinburg"}`.

Пример JSON для POST или PUT бронирования. Для серии POST также принимает
`weeks`. Даты в примере иллюстрируют контракт, для записи используйте
будущий рабочий день и передайте `X-User-Id`.

```json
{
  "start": "2027-01-04T10:00:00+05:00",
  "end": "2027-01-04T11:00:00+05:00"
}
```

Фрагмент ответа содержит `"start":"2027-01-04T05:00:00Z"` и
`"end":"2027-01-04T06:00:00Z"`. Те же UTC-значения допустимы на входе.
Момент без смещения, отсутствующая дата или неверный формат дают HTTP 400.
Невозможный будущий слот серии даёт `422 InvalidLocalTime`.
`GET /rooms/{roomId}/schedule?date=YYYY-MM-DD` использует календарный день
университета. Пустой параметр даты отклоняется. При отсутствии параметра
используется текущая дата в зоне университета.

## Проверки MVP-02

| Решение | Подтверждение | Статус |
|---|---|---|
| TD-01 | Запуск обоих приложений с `America/New_York` и отказ с несуществующим идентификатором | подтверждено |
| TD-02 | `TimeSlot_RequiresUtc` и `UtcFile_RestoresExactTicksAndKindAfterReopen` | подтверждено |
| TD-03 | API-тесты эквивалентного смещения, POST/PUT без смещения, ответа с Z и формата даты расписания | подтверждено |
| TD-04 | Консольный прогон ввода, чтения расписания и отказов на пропущенном и повторяющемся часе | подтверждено для консоли |
| TD-05 | Тесты Room, BookingRules, UniversityCalendar и API проверяют шкалу UTC и календарные ограничения | подтверждено |
| TD-06 | Оба клиента используют `BookingService.GetSchedule`, общий `UniversityCalendar` и `IClock.UtcNow`. Проверено на одной БД | подтверждено |
| TD-07 | Диагностика значения по умолчанию, переопределения и раннего отказа в обоих приложениях | подтверждено |
| TD-08 | `Configuration_OnlyExposesTheIanaZone` | подтверждено |
| TD-09 | `Policy_ReturnsFirstViolatedRule` и `Policy_PreservesExistingRulesAndTheirPrecedence` | подтверждено |
| TD-10 | `PastRule_RejectsOneTickBeforeNowAndAllowsEquality` | подтверждено |
| TD-11 | Тесты границ и середины будущего слота. HTTP 422 без изменения исходной брони и без уведомления. Явный момент в повторяющийся час принят | подтверждено |
| TD-12 | Отдельная UTC-схема и `LegacyFile_IsRejectedWithoutChangingItsBytes` | сохранность подтверждена, инвентаризация вне этапа |
| TD-13 | `GetDayPeriod_ConvertsBothLocalMidnights` для 23 и 25 часов и `Schedule_UsesLocalDayIntersectionAndExclusiveEnd` | подтверждено |

| Критерий | Тест или диагностика | Результат |
|---|---|---|
| AC-TIME-01 | `ExplicitOffsets_IdentifyTheSameBookingAndResponsesUseZ` | подтверждено |
| AC-TIME-02 | `UtcFile_RestoresExactTicksAndKindAfterReopen` и перезапуск API | подтверждено |
| AC-TIME-03 | `PostAndPut_RejectInvalidOrMissingOffset` | подтверждено |
| AC-TIME-04 | `ExplicitOffsets_IdentifyTheSameBookingAndResponsesUseZ` и `Schedule_UsesLocalDayIntersectionAndExclusiveEnd` | подтверждено |
| AC-TIME-05 | `Book_UsesUniversityCalendar` | подтверждено |
| AC-TIME-06 | `Book_UsesUniversityCalendar` для 08:00 и 22:00 | подтверждено |
| AC-TIME-07 | `Book_UsesUniversityCalendar`, код `OutsideWorkingHours` и HTTP 422 | подтверждено |
| AC-TIME-08 | `Book_UsesUniversityCalendar` с переходом через местную полночь | подтверждено |
| AC-TIME-09 | `Book_UsesUniversityCalendar` с пятницей UTC и субботой университета | подтверждено |
| AC-TIME-10 | `ExplicitOffsets_IdentifyTheSameBookingAndResponsesUseZ`, HTTP 409 | подтверждено |
| AC-TIME-11 | `Schedule_UsesLocalDayIntersectionAndExclusiveEnd` и проверка даты по умолчанию | подтверждено |
| AC-TIME-12 | `Weekly_PreservesLocalHoursAcrossSeasonalChange` | подтверждено |
| AC-TIME-13 | Одинаковые сценарии в процессах с `TZ=UTC`, `Asia/Yekaterinburg`, `America/New_York` | подтверждено |
| AC-TIME-14 | API создал бронь, консоль отобразила её и создала другую, после рестарта API прочитал обе | подтверждено |
| AC-TIME-15 | 91 прежний тест после обновления входных данных, 122 теста в итоговом прогоне | подтверждено |
| AC-TIME-16 | 31 новый модульный и интеграционный тест | подтверждено |
| AC-TIME-17 | Оба процесса отклонили `Etc/NoSuchZone` до создания файла | подтверждено |
| AC-TIME-18 | `LocalInput_RejectsNonexistentAndAmbiguousTime`, `Weekly_RejectsGapOrRepeatedHourAtBoundaryOrWithinSlot` и ручной ввод через stdin | подтверждено для консоли и серий |
| AC-TIME-19 | Сравнение зоны по умолчанию и `America/New_York`, ранний отказ с неверной зоной | подтверждено |
| AC-TIME-20 | `Configuration_OnlyExposesTheIanaZone` | подтверждено |
| AC-TIME-21 | `Policy_ReturnsFirstViolatedRule` и `Policy_PreservesExistingRulesAndTheirPrecedence` | подтверждено |
| AC-TIME-22 | `PastRule_RejectsOneTickBeforeNowAndAllowsEquality` | подтверждено |
| AC-TIME-23 | `Series_RejectsAnInteriorGapWithoutDisplacingOrNotifying` и тесты границ будущих слотов | подтверждено |
| AC-TIME-24 | `ExplicitOffset_IsAllowedInTheRepeatedLocalHour` | подтверждено |
| AC-TIME-25 | Решение о новом файле и побайтовая проверка отказа на старой тестовой БД | сохранность подтверждена. Происхождение реальных старых записей проверяется только при согласованной необходимости переноса |
| AC-TIME-26 | `Schedule_UsesLocalDayIntersectionAndExclusiveEnd`, пересекающая полночь бронь в обоих днях | подтверждено |
| AC-TIME-27 | `Schedule_UsesLocalDayIntersectionAndExclusiveEnd`, конец ровно на границе дня | подтверждено |

При проверке расписания и свободных окон интервалы полуоткрытые. Поиск
максимальных свободных окон остаётся независимым от политик бронирования.
Существующие тесты `RoomTests.GetFreeSlots_*` проверяют границы, сортировку
и максимальность окон.
