# Справочник API

Для фронтенда. Базовый адрес — `http://localhost:5000`, интерактивная версия — `/swagger`.
Общая картина системы — в [architecture.md](architecture.md).

## Содержание

- [Общие правила](#общие-правила)
- [Ошибки](#ошибки)
- [Аутентификация и пользователи](#аутентификация-и-пользователи)
- [Приём заявки из ERP](#приём-заявки-из-erp)
- [Поставки (акты)](#поставки-акты)
- [Коробки](#коробки)
- [Досмотр](#досмотр)
- [Расхождения](#расхождения)
- [Отгрузка](#отгрузка)
- [Фотографии](#фотографии)
- [Перечисления](#перечисления)
- [Типичные экраны](#типичные-экраны)

---

## Общие правила

**Авторизация.** Все эндпоинты, кроме `POST /api/auth/login`, `POST /api/integration/erp/orders`
и `GET /health`, требуют заголовок:

```
Authorization: Bearer <accessToken>
```

Токен живёт 720 минут (12 часов). Роль зашита в токен, поэтому изменение роли или отключение
учётной записи **не действуют до перелогина**.

**Пустые поля отсутствуют в ответе.** Сериализация настроена с `WhenWritingNull`: если
значение `null`, ключа в JSON не будет вовсе. Читать нужно через «ключа может не быть»,
а не через «значение может быть null».

```jsonc
// акт без фактического количества
{ "id": "...", "actNumber": "ALINA/1", "plannedBoxCount": 15 }   // actualBoxCount отсутствует
```

**Перечисления — строки.** И в запросах, и в ответах: `"Storekeeper"`, `"Received"`, `"Seal"`.

**Даты** — ISO 8601 со смещением: `2026-08-03T05:31:00+00:00`. Исключение — `shipmentDate`,
это дата без времени: `"2026-06-19"`.

**Числа с дробной частью** — `decimal`, приходят как JSON-числа: `0.24`, `480.0`.

**Идентификаторы** — GUID строкой.

---

## Ошибки

Все ошибки бизнес-логики возвращаются как `application/problem+json`:

```json
{
  "type": "about:blank",
  "title": "Этот код уже присвоен другой коробке",
  "status": 409,
  "code": "code_taken"
}
```

Ориентироваться нужно на `code` — он машиночитаемый и стабильный. `title` предназначен для
показа пользователю.

**Исключение:** ошибки валидации модели ASP.NET (пропущено обязательное поле, неверный тип)
возвращаются в стандартном формате с полем `errors`, без `code`:

```json
{
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "Lines[0].FactoryArticle": ["The FactoryArticle field is required."] }
}
```

### Коды состояния

| Код | Когда |
|---|---|
| 200 | успех с телом |
| 201 | создано (`POST /api/deliveries`, `POST /api/boxes/pools`), тело `{ "id": "..." }` |
| 204 | успех без тела |
| 400 | ошибка валидации |
| 401 | нет токена, токен истёк или неверные учётные данные |
| 403 | роль не подходит, учётная запись отключена |
| 404 | объект не найден |
| 409 | нарушено бизнес-правило |
| 413 | файл больше допустимого |
| 500 | внутренняя ошибка |

### Каталог кодов ошибок

| `code` | HTTP | Смысл |
|---|---|---|
| `validation_failed` | 400 | нарушено правило валидации, текст в `title` |
| `invalid_credentials` | 401 | неверный логин или пароль |
| `user_disabled` | 403 | учётная запись отключена |
| `forbidden` | 403 | действие недоступно этому пользователю |
| `not_found` | 404 | объект не найден |
| `login_taken` | 409 | логин уже занят |
| `last_admin` | 409 | нельзя отключить последнего администратора |
| `delivery_locked` | 409 | акт занят другим сотрудником |
| `out_of_order` | 409 | нарушена очерёдность актов внутри заявки |
| `not_locked` | 409 | акт не взят в работу |
| `invalid_status` | 409 | действие недопустимо в текущем статусе |
| `already_marked` | 409 | у коробки уже есть код, нужен перевыпуск |
| `code_taken` | 409 | код маркировки занят |
| `not_marked` | 409 | у коробки нет кода маркировки |
| `line_from_other_order` | 409 | позиция относится к другой заявке |
| `line_boxes_exceeded` | 409 | по позиции уже определено `cartonCount` коробок |
| `box_not_identified` | 409 | не указано, какой товар в коробке |
| `items_already_approved` | 409 | товар нужно указать до подтверждения позиций |
| `already_pooled` | 409 | коробка уже входит в пул |
| `not_pooled` | 409 | коробка не входит в пул |
| `mixed_deliveries` | 409 | в пул попали коробки из разных поставок |
| `box_in_pool` | 409 | нужно сканировать код пула, а не вложенной коробки |
| `no_plan` | 409 | по заявке нет ни одной позиции |
| `inspection_closed` | 409 | досмотр уже завершён |
| `items_not_approved` | 409 | не все позиции подтверждены |
| `cz_not_applied` | 409 | не для всех позиций нанесён Честный знак |
| `cz_not_required` | 409 | Честный знак для позиции не требуется |
| `packaging_not_acknowledged` | 409 | не подтверждена доп. упаковка |
| `packaging_not_required` | 409 | доп. упаковка не требуется |
| `already_shipped` | 409 | коробка уже отгружена |
| `already_loaded` | 409 | коробка уже погружена |
| `already_in_packaging` | 409 | коробка уже передана упаковщику |
| `not_in_packaging` | 409 | коробка не передавалась упаковщику |
| `not_loading` | 409 | машина опломбирована, погрузка закрыта |
| `empty_shipment` | 409 | в машину не погружено ни одной коробки |
| `not_sealed` | 409 | машина не опломбирована |
| `seal_photo_required` | 409 | нужна фотография пломбы |
| `already_resolved` | 409 | по акту уже принято решение |
| `stale_version` | 409 | запись изменена другим пользователем, обновите данные |
| `payload_too_large` | 413 | файл больше `Storage:MaxPhotoSizeBytes` |
| `internal_error` | 500 | внутренняя ошибка |

---

## Аутентификация и пользователи

### `POST /api/auth/login` — вход

Без авторизации.

```json
{ "login": "keeper", "password": "Passw0rd!" }
```

**200**

```json
{
  "accessToken": "eyJhbGciOi...",
  "expiresAt": "2026-08-03T17:18:00+00:00",
  "userId": "e2fab8dd-f518-4eb1-9d6d-2c1719a0be8a",
  "fullName": "Кладовщик Ли",
  "role": "Storekeeper"
}
```

Ошибки: `401 invalid_credentials`, `403 user_disabled`.

Демонстрационные учётки, пароль у всех `Passw0rd!`:
`admin`, `keeper` (кладовщик), `inspector` (досмотрщик), `packer` (упаковщик),
`manager` (руководитель склада).

### `GET /api/auth/users` — список пользователей

Роль: `Admin`. **200** — массив `UserDto`:

```json
[{ "id": "...", "login": "keeper", "fullName": "Кладовщик Ли", "role": "Storekeeper", "isActive": true }]
```

### `POST /api/auth/users` — создать пользователя

Роль: `Admin`.

```json
{ "login": "keeper2", "password": "Passw0rd!", "fullName": "Кладовщик Чжао", "role": "Storekeeper" }
```

**200** — `UserDto`. Пароль минимум 8 символов. Ошибки: `409 login_taken`, `400 validation_failed`.

### `POST /api/auth/users/{id}/deactivate` — отключить

Роль: `Admin`. **204**. Вход становится невозможен, история сохраняется.
Уже выданный токен продолжает работать до истечения срока.
Ошибка: `409 last_admin`.

### `POST /api/auth/users/{id}/activate` — вернуть доступ

Роль: `Admin`. **204**.

### `POST /api/auth/users/{id}/reset-password` — сбросить пароль

Роль: `Admin`.

```json
{ "newPassword": "NewPassw0rd!" }
```

**204**. Минимум 8 символов. Смены пароля самим пользователем нет. Уже выданные токены
продолжают действовать до истечения срока.

---

## Приём заявки из ERP

### `POST /api/integration/erp/orders` — вебхук заявки

**Без авторизации.** Идемпотентен по `erpOrderId`: повтор обновляет строки, а не создаёт дубль.

Разбор формата и соответствие колонкам китайской таблицы — в
[erp-order-contract.md](erp-order-contract.md).

```jsonc
{
  "erpOrderId": "ALINA-2026-06-19-YIWU",   // обязательно, ≤100, ключ идемпотентности
  "clientName": "ALINA",                    // обязательно, ≤300
  "shipmentDate": "2026-06-19",             // необязательно
  "originCity": "义乌",                      // необязательно, ≤200
  "lines": [                                // обязательно, непустой
    {
      "erpLineId": "L001",                  // необязательно, ≤100
      "factoryArticle": "JY-4013",          // ОБЯЗАТЕЛЬНО, ≤100 — ключ позиции
      "shippingMark": "ALINA-6-80",         // необязательно, ≤200
      "productName": "遥控警车悍达尼克4*4（充电）", // ОБЯЗАТЕЛЬНО, ≤500
      "productNameRu": "Машина р/у 4x4",     // необязательно, ≤500
      "photoUrl": "https://erp/photos/a.jpg",// необязательно, ≤1000
      "cartonCount": 5,                      // ОБЯЗАТЕЛЬНО, 1…100 000
      "unitsPerCarton": 36,                  // ОБЯЗАТЕЛЬНО, 1…1 000 000
      "cartonLengthCm": 83,                  // необязательно, 0.01…10 000
      "cartonWidthCm": 34,
      "cartonHeightCm": 85,
      "cartonGrossWeightKg": 20,             // необязательно, 0.001…100 000
      "material": "塑料",                     // необязательно, ≤200
      "specialNote": null,                   // необязательно, ≤1000
      "tnVedCode": "9503007500",             // необязательно, ≤20
      "requiresChestnyZnak": false,          // ОБЯЗАТЕЛЬНО
      "requiresExtraPackaging": false        // ОБЯЗАТЕЛЬНО
    }
  ]
}
```

**200** — `{ "orderId": "..." }`

Присылать не надо: объём коробки, общий объём и общий вес — считаются на нашей стороне.

**Все обязательные поля проверяются.** Количества и признаки обязательны намеренно: у чисел
и логических значений нет состояния «не прислали», и забытое поле молча превращалось бы в
`0` или `false` — заявка принималась бы с 200, а досмотрщик получал план «0 штук» или товар
уезжал без Честного знака. Теперь отсутствие поля даёт понятный 400:

```json
{ "status": 400, "errors": {
  "Lines[0].CartonCount": ["The CartonCount field is required."],
  "Lines[0].RequiresChestnyZnak": ["The RequiresChestnyZnak field is required."] } }
```

Превышение длины тоже даёт 400 с именем поля, а не 500:

```json
{ "status": 400, "errors": {
  "Lines[0].FactoryArticle": ["The field FactoryArticle must be a string with a maximum length of 100."] } }
```

Ключ позиции при повторной выгрузке — `erpLineId`, если он пришёл, иначе `factoryArticle`.
Позиции, пропавшие из новой выгрузки, удаляются, но только если на них не ссылаются
карточки коробок и строки досмотра.

**Каждая доставка журналируется** в `inbox_messages`, включая повторные: повтор
перезаписывает заявку, и без записи разобраться, что именно присылала ERP, невозможно.

---

## Поставки (акты)

Заявка — это что приедет. Акт — это одна машина. **ERP актов не присылает**, их заводит
кладовщик.

### `GET /api/deliveries` — список актов

Роли: любая складская. **200** — массив:

```json
[{
  "id": "...", "actNumber": "ALINA-2026-06-19-YIWU/1", "clientName": "ALINA",
  "status": "Receiving", "plannedBoxCount": 15, "actualBoxCount": 16,
  "arrivedAt": "2026-08-03T05:00:00+00:00", "isLocked": true, "lockedByLogin": "keeper"
}]
```

Отсортировано по времени получения заявки из ERP, затем по номеру поставки — порядок работы
кладовщика уже отражён.

Показываются только статусы до `Inspecting` включительно. `Inspected` и `Shipped` из списка
исчезают, эндпоинта «все акты» нет.

**Внимание:** `lockedByLogin` заполняется даже после истечения блокировки. Ориентироваться
надо на `isLocked`. Номера машины и водителя в списке нет.

### `GET /api/deliveries/{id}` — карточка акта

Роли: любая складская. **200**:

```json
{
  "id": "...", "orderId": "...", "actNumber": "ALINA-2026-06-19-YIWU/1",
  "clientName": "ALINA", "status": "Received", "sequenceNumber": 1,
  "vehicleNumber": "京A12345", "driverName": "Li Wei",
  "arrivedAt": "...", "plannedBoxCount": 15, "actualBoxCount": 16,
  "totalWeightKg": 480.0, "averageBoxWeightKg": 30.0,
  "closedAt": "...", "isLocked": true, "lockedByUserId": "...",
  "plannedLines": [ /* OrderLineDto */ ],
  "boxes": [ /* BoxListItemDto */ ]
}
```

`averageBoxWeightKg` — оценка, в базе не хранится.

**`OrderLineDto`:**

```json
{
  "id": "...", "factoryArticle": "JY-4013", "shippingMark": "ALINA-6-80",
  "productName": "遥控警车悍达尼克4*4（充电）", "productNameRu": "Машина р/у 4x4",
  "photoUrl": "https://erp/photos/a.jpg",
  "cartonCount": 5, "unitsPerCarton": 36, "plannedTotalUnits": 180,
  "cartonLengthCm": 83.0, "cartonWidthCm": 34.0, "cartonHeightCm": 85.0,
  "cartonVolumeM3": 0.24, "plannedTotalVolumeM3": 1.2,
  "cartonGrossWeightKg": 20.0, "plannedGrossWeightKg": 100.0,
  "material": "塑料", "specialNote": "M",
  "tnVedCode": "9503007500", "requiresChestnyZnak": false, "requiresExtraPackaging": false
}
```

**`BoxListItemDto`:**

```json
{
  "id": "...", "markingCode": "BOX-0001", "status": "Measured", "kind": "Single",
  "lengthCm": 40.0, "widthCm": 30.0, "heightCm": 25.0, "volumeM3": 0.03,
  "storageLocation": "A-12-34", "parentBoxId": null,
  "orderLineId": "...", "factoryArticle": "JY-4013"
}
```

### `POST /api/deliveries` — создать акт под машину

Роли: `Storekeeper`, `Admin`.

```jsonc
{
  "orderId": "95a0dcc4-...",       // обязательно
  "plannedBoxCount": 0,            // 0 = взять сумму cartonCount из заявки
  "vehicleNumber": "京A12345",      // необязательно, ≤50
  "driverName": "Li Wei"           // необязательно, ≤200
}
```

**201** — `{ "id": "..." }`. Номер акта складывается сам: `{erpOrderId}/{порядковый номер}`.

### `POST /api/deliveries/{id}/open` — взять в работу

Роли: `Storekeeper`, `Admin`. **204**.

Проверяет очерёдность внутри заявки, захватывает блокировку на 30 минут, переводит
`AwaitingArrival → Receiving` и проставляет время прибытия.

Ошибки: `409 delivery_locked`, `409 out_of_order`.

Очерёдность действует **только внутри одной заявки**. Между разными заявками порядка нет.

### `POST /api/deliveries/{id}/release` — снять блокировку

Роли: `Storekeeper`, `Admin`. **204**. Доступно владельцу блокировки и администратору.

### `POST /api/deliveries/{id}/close-receiving` — закрыть приёмку

Роли: `Storekeeper`, `Admin`.

```json
{ "actualBoxCount": 16, "totalWeightKg": 480, "comment": "Приехало на одно место больше" }
```

**204**. Один вызов делает всё сразу:

1. фиксирует фактическое количество мест и суммарный вес машины;
2. **создаёт карточки коробок** по фактическому количеству — до этого коробок не существует;
3. при расхождении по количеству заводит акт `BoxCountMismatch`;
4. при выходе веса за допуск заводит акт `WeightMismatch`;
5. кладёт в outbox `DeliveryReceived`.

После успеха водителя можно отпускать: проставляется `closedAt`, статус `Received`.

Ошибки: `409 not_locked` (акт не взят в работу вами), `409 invalid_status` (повторно закрыть
нельзя).

**Сверка веса.** Плановый вес берётся из заявки: клиент указывает вес брутто одной коробки
по каждой позиции. Допуск — `Warehouse:WeightTolerancePercent`, согласовано **2%**.

**Груз принимается на склад всегда**, независимо от расхождения: карточки коробок создаются,
акт закрывается, процесс продолжается. При отклонении больше 2% дополнительно составляется
акт `WeightMismatch` и уходит сообщение в ERP `DiscrepancyReported`:

```json
{
  "deliveryId": "...", "actNumber": "ALINA-2026-06-19-YIWU/1",
  "type": "WeightMismatch",
  "plannedWeightKg": 100.0, "actualWeightKg": 112,
  "deviationPercent": 12.0, "tolerancePercent": 2,
  "plannedWeightIsEstimate": false,
  "accepted": true
}
```

Текст акта о несоответствии:

```
Расхождение по весу: план 100.000 кг, факт 112 кг, отклонение 12.00% при допуске 2%.
Груз принят на склад, расхождение передано в ERP.
```

Отклонение считается в обе стороны — и перевес, и недовес.

Если акт покрывает лишь часть мест заявки, плановый вес пересчитывается пропорционально
количеству мест; в сообщении для ERP это помечено `plannedWeightIsEstimate: true`.
Если вес коробки в заявке не заполнен, сверки не будет.

**Внимание для фронтенда:** у акта `WeightMismatch` поля `plannedValue` и `actualValue`
**отсутствуют** — они целочисленные, а вес дробный. Значения есть только в тексте
`description` и в сообщении для ERP.

### `GET /api/deliveries/{id}/discrepancies` — акты о несоответствии

Роли: любая складская. Параметр `?status=Open|Resolved|Rejected`. **200** — массив `DiscrepancyDto`.

### `POST /api/deliveries/{id}/discrepancies` — составить акт

Роли: любая складская.

```jsonc
{
  "type": "QuantityMismatch",      // DiscrepancyType
  "boxId": "...",                  // необязательно
  "inspectionItemId": "...",       // необязательно
  "plannedValue": 36,              // необязательно
  "actualValue": 34,               // необязательно
  "description": "Недостача 2 шт"  // ОБЯЗАТЕЛЬНО, непустое
}
```

**200** — `DiscrepancyDto`. Пустое описание → `400 validation_failed`.

---

## Коробки

### `GET /api/boxes` — список с фильтрами

Роли: любая складская. Все параметры необязательны и складываются по «и».

| Параметр | Смысл |
|---|---|
| `deliveryId` | коробки одной поставки |
| `status` | `BoxStatus`, например `AwaitingPackaging` |
| `kind` | `Single` или `Pool` |
| `marked` | `true` — только с кодом, `false` — только без кода |
| `parentBoxId` | содержимое конкретного пула |
| `take` | сколько вернуть, по умолчанию 200, максимум 500 |

**200** — массив `BoxListItemDto`, по возрастанию времени создания.

Готовые запросы под рабочие экраны:

```
GET /api/boxes?deliveryId={id}&marked=false     ← экран маркировки: что ещё не наклеено
GET /api/boxes?status=AwaitingPackaging          ← задание упаковщику
GET /api/boxes?deliveryId={id}&status=Placed     ← задание погрузчику
GET /api/boxes?parentBoxId={poolId}              ← что внутри пула
```

### `GET /api/boxes/{id}` и `GET /api/boxes/by-code/{code}`

Роли: любая складская. Второй — точка входа для сканера QR.

`GET /api/boxes/by-code/{code}?resolvePool=true` вернёт **пул**, если отсканирован код
вложенной коробки. При погрузке едет пул целиком, а на коробке внутри остался её
собственный код — без этого флага сканер получил бы вложенную коробку и упёрся в
`409 box_in_pool`. Если коробка не в пуле, флаг ничего не меняет.

**200** — `BoxDetailDto`:

```json
{
  "id": "...", "deliveryId": "...", "actNumber": "ALINA/1",
  "markingCode": "BOX-0001", "status": "Measured", "kind": "Single",
  "lengthCm": 40.0, "widthCm": 30.0, "heightCm": 25.0, "volumeM3": 0.03,
  "estimatedWeightKg": 30.0, "actualWeightKg": null,
  "storageLocation": "A-12-34", "parentBoxId": null, "childBoxIds": [],
  "plannedLines": [ /* OrderLineDto */ ],
  "events": [ { "id": 12, "type": "Measured", "payloadJson": "{...}", "userId": "...", "occurredAt": "..." } ]
}
```

`estimatedWeightKg` — средний вес места по поставке, оценка. `plannedLines` содержит **одну**
позицию, если коробка привязана к строке заявки, иначе весь состав заявки.
`events` — последние 100 событий, новые сверху.

### `POST /api/boxes/{id}/marking` — наклеить этикетку

Роли: `Storekeeper`, `Admin`.

```json
{ "markingCode": "BOX-0001" }
```

**204**. Код 4…200 символов.

**Товар в коробке здесь не указывается.** Кладовщик его не знает: коробки приезжают
закрытыми, содержимое определяет досмотрщик при вскрытии — см.
[`POST /api/inspections/{id}/identify`](#post-apiinspectionsidentify--определить-товар-в-коробке).

Ошибки: `409 already_marked` (для замены — перевыпуск), `409 code_taken`,
`400 validation_failed`.

### `POST /api/boxes/{id}/marking/reissue` — перевыпуск QR

Роли: любая складская.

```json
{ "newMarkingCode": "BOX-0001-R", "reason": "Этикетка повреждена при вскрытии" }
```

**204**. Коробка остаётся той же сущностью: габариты, история и результаты досмотра
сохраняются. Старый код закрывается в истории с причиной и временем.

Ошибки: `409 code_taken`, `400 validation_failed` (причина обязательна).

### `POST /api/boxes/{id}/dimensions` — обмер

Роли: `Storekeeper`, `Admin`.

```json
{ "lengthCm": 40, "widthCm": 30, "heightCm": 25 }
```

**204**. Каждое значение 0.1…10 000. Объём считается автоматически, округление до литра
(3 знака) — так же, как плановый объём в заявке, чтобы план и факт не расходились на разряде
округления. Статус коробки `Received → Measured`. В outbox уходит `BoxMeasured`.

**Статус поставки двигается сам:** первая обмеренная коробка переводит акт в `Measuring`,
последняя — в `Measured`. Пулы и отменённые коробки не учитываются.

Ошибка: `409 not_marked` — сначала нужен код маркировки.

Работа по QR — в два вызова: `GET /api/boxes/by-code/{code}` → взять `id` → `POST .../dimensions`.

### `POST /api/boxes/{id}/request-location` — запросить место у ERP

Роли: любая складская. **204**. Записывает `storageLocation`, статус `Placed`.
Сейчас ERP-ответ — заглушка, адрес генерируется детерминированно.

Нужен для коробок, которым доп. упаковка не требуется: у остальных место запрашивается
автоматически после упаковки.

### `POST /api/boxes/{id}/send-to-packaging` — передать упаковщику

Роли: любая складская. **204**. Статус `AwaitingPackaging`, событие `SentToPackaging`.

При завершении досмотра, где требуется доп. упаковка, передача фиксируется **автоматически** —
этот вызов нужен для остальных случаев.

Ошибки: `409 already_shipped`, `409 already_in_packaging`.

### `POST /api/boxes/{id}/packaging-complete` — упаковка выполнена

Роли: любая складская. **204**. Статус `Packed`, событие `Packed`, затем **место на складе
запрашивается у ERP автоматически** — коробка становится `Placed` с заполненным
`storageLocation`.

Ошибка: `409 not_in_packaging` — коробка не передавалась упаковщику.

### `POST /api/boxes/pools` — объединить в пул

Роли: любая складская.

```json
{ "boxIds": ["...", "..."], "poolMarkingCode": "POOL-0001" }
```

**201** — `{ "id": "..." }`. Пул — это коробка с `kind: "Pool"` и собственным кодом.
Вложенные коробки получают `parentBoxId` и статус `Pooled`, продолжая существовать.

Минимум две коробки, все из одной поставки, ни одна не должна быть уже в пуле.
Ошибки: `400 validation_failed`, `409 code_taken`, `409 mixed_deliveries`, `409 already_pooled`.

### `POST /api/boxes/pools/{id}/dissolve` — разобрать пул

Роли: любая складская. **204**. Пул переходит в `Cancelled`, дочерние коробки возвращаются
в то состояние, в котором были до вложения: размещённая на складе остаётся `Placed` с прежним
местом, обмеренная — `Measured`, остальные — `Received`. Ошибка: `409 already_shipped`.

### `POST /api/boxes/{id}/remove-from-pool` — изъять одну коробку из пула

Роли: любая складская. **204**. Остальные коробки остаются в пуле. Статус изъятой
восстанавливается по тому же правилу, что и при расформировании.

**Если изъяли последнюю коробку, пул закрывается** — переходит в `Cancelled`: пустой пул
отгружать нечем, а добавить коробки обратно в существующий пул нельзя.

Ошибки: `409 not_pooled` (коробка не в пуле), `409 already_shipped` (пул уже погружен).

---

## Досмотр

Все эндпоинты — роли `Inspector`, `Admin`.

### `POST /api/inspections/start` — сканировать QR

```json
{ "markingCode": "BOX-0001" }
```

**200** — `InspectionDto`. Если по коробке уже есть незавершённый досмотр, вернётся он же.

```json
{
  "id": "...", "boxId": "...", "markingCode": "BOX-0001", "status": "InProgress",
  "extraPackagingRequired": true, "extraPackagingAcknowledged": false,
  "startedAt": "...", "completedAt": null,
  "items": [{
    "id": "...", "orderLineId": "...",
    "productName": "遥控警车悍达尼克4*4（充电）", "photoUrl": "https://erp/photos/a.jpg",
    "plannedQuantity": 36, "actualQuantity": null, "isApproved": false,
    "chestnyZnakRequired": true, "chestnyZnakApplied": false,
    "comment": null, "hasDiscrepancy": false, "photoIds": []
  }]
}
```

Коробка переходит в `UnderInspection`, поставка — в `Inspecting`.
Ошибки: `409 already_shipped`, `409 no_plan`, `404 not_found`.

**В `items` перечислены все позиции заявки как кандидаты** — что именно в коробке, пока
неизвестно. Следующий шаг обязателен.

### `POST /api/inspections/{id}/identify` — определить товар в коробке

```json
{ "orderLineId": "..." }
```

**200** — `InspectionDto`, в котором осталась **одна** позиция: та, что досмотрщик указал.
`plannedQuantity` берётся из `unitsPerCarton` этой позиции, `extraPackagingRequired`
пересчитывается по ней же.

Коробка привязывается к позиции заявки, в журнал пишется событие `ContentIdentified`.

Вызывать **до** подтверждения позиций: иначе введённые количества относились бы к строкам,
которых в коробке нет.

Ошибки:

| Код | Когда |
|---|---|
| `409 items_already_approved` | позиции уже подтверждены |
| `409 line_from_other_order` | позиция относится к другой заявке |
| `409 line_boxes_exceeded` | по позиции уже определено `cartonCount` коробок |
| `404 not_found` | позиция не найдена |

### `POST /api/inspections/{id}/items/{itemId}/approve` — подтвердить позицию

```json
{ "actualQuantity": 34, "comment": "Не хватает двух штук" }
```

**200** — `InspectionDto`. `plannedQuantity` показывается досмотрщику, `actualQuantity` он
заполняет. При расхождении `hasDiscrepancy` становится `true`, и при завершении досмотра
акт о несоответствии создастся автоматически.

### `POST /api/inspections/{id}/items/{itemId}/chestny-znak` — отметить нанесение

```json
{ "applied": true }
```

**200** — `InspectionDto`. Фиксируется факт нанесения на позицию целиком, а не по каждому коду.
Ошибка: `409 cz_not_required`.

### `POST /api/inspections/{id}/acknowledge-packaging` — подтвердить доп. упаковку

**200** — `InspectionDto`. Признак приходит из ERP полем `requiresExtraPackaging`.
Ошибка: `409 packaging_not_required`.

### `POST /api/inspections/{id}/complete` — завершить досмотр

**200** — `InspectionDto` со статусом `Completed` или `CompletedWithDiscrepancy`.

Проверяет: товар в коробке определён, все позиции подтверждены, Честный знак нанесён где
требуется, доп. упаковка подтверждена. По каждой разошедшейся позиции создаётся акт о
несоответствии. В outbox уходит `InspectionCompleted` с плановыми и фактическими количествами.

**Что происходит с коробкой:**

| Условие | Статус | Место на складе |
|---|---|---|
| нужна доп. упаковка | `AwaitingPackaging` | запросится после упаковки |
| расхождение по количеству | `Discrepancy` | запрашивается сразу |
| обычный случай | `Placed` | запрашивается сразу |

Место запрашивается автоматически, чтобы кладовщик отсканировал QR и сразу увидел, куда
нести коробку.

**Поставка переходит в `Inspected` автоматически**, когда досмотрена последняя коробка.

Ошибки: `409 box_not_identified` (не указан товар), `409 items_not_approved`,
`409 cz_not_applied`, `409 packaging_not_acknowledged`, `409 inspection_closed`,
`403 forbidden` (досмотр ведёт другой сотрудник).

---

## Расхождения

### `GET /api/discrepancies` — список

Роли: любая складская. Параметры `?deliveryId=...&status=Open`. **200** — до 500 записей,
новые сверху.

**`DiscrepancyDto`:**

```json
{
  "id": "...", "deliveryId": "...", "boxId": "...",
  "type": "QuantityMismatch", "status": "Open",
  "plannedValue": 36, "actualValue": 34,
  "description": "Недостача 2 шт",
  "reportedByUserId": "...", "reportedAt": "...", "photoIds": ["..."]
}
```

### `POST /api/discrepancies/{id}/resolve` — решение по акту

Роль: `Admin` (временно, пока роль руководителя склада не наполнена).

```json
{ "comment": "Согласовано с клиентом", "accepted": true }
```

**200** — `DiscrepancyDto`. Ошибка: `409 already_resolved`.

---

## Отгрузка

Все эндпоинты — роли `Storekeeper`, `Admin`.

### `POST /api/shipments` — создать отгрузку

```json
{ "vehicleNumber": "京B77777", "driverName": "Чжан" }
```

**200** — `ShipmentDto`:

```json
{
  "id": "...", "shipmentNumber": "SHP-202608-0001", "status": "Loading",
  "vehicleNumber": "京B77777", "driverName": "Чжан",
  "sealNumber": null, "sealedAt": null, "departedAt": null,
  "boxes": [ /* BoxListItemDto */ ], "photoIds": []
}
```

### `POST /api/shipments/{id}/load` — сканировать коробку при погрузке

```json
{ "markingCode": "BOX-0001" }
```

**200** — `ShipmentDto`. Повторное сканирование той же коробки не считается ошибкой.
Дочерние коробки пула уезжают вместе с ним.

Ошибки: `409 not_loading`, `409 already_loaded`, `409 box_in_pool` (нужен код пула), `404 not_found`.

### `POST /api/shipments/{id}/seal` — опломбировать

```json
{ "sealNumber": "SEAL-77123" }
```

**200** — `ShipmentDto` со статусом `Sealed`. После этого погрузка закрыта.
Ошибки: `409 not_loading`, `409 empty_shipment`, `400 validation_failed`.

### `POST /api/shipments/{id}/depart` — отправить машину

**200** — `ShipmentDto` со статусом `Departed`. Все коробки переходят в `Shipped`,
полностью уехавшие поставки закрываются, в outbox уходит `ShipmentDeparted`.

Ошибки: `409 not_sealed`, **`409 seal_photo_required`** — нужна фотография пломбы,
загруженная отдельным вызовом.

---

## Фотографии

### `POST /api/photos` — загрузить

Роли: любая складская. `multipart/form-data`:

| Поле | Смысл |
|---|---|
| `kind` | `PhotoKind`: `Product`, `BoxExterior`, `Discrepancy`, `Seal`, `LoadedVehicle` |
| `file` | файл, форматы `.jpg`, `.jpeg`, `.png`, `.webp`, до 10 МБ |
| `boxId` | привязка к коробке |
| `inspectionItemId` | привязка к позиции досмотра |
| `discrepancyReportId` | привязка к акту о несоответствии |
| `shipmentId` | привязка к отгрузке |

Хотя бы одна привязка обязательна.

**200**:

```json
{ "id": "...", "kind": "Seal", "originalFileName": "seal.jpg", "sizeBytes": 160, "uploadedAt": "..." }
```

Ошибки: `400 validation_failed` (пустой файл, нет привязки, неподдерживаемый формат),
`413 payload_too_large`.

```bash
curl -X POST http://localhost:5000/api/photos -H "Authorization: Bearer $T" \
  -F "kind=Seal" -F "file=@seal.jpg;type=image/jpeg" -F "shipmentId=$ID"
```

### `GET /api/photos/{id}` — скачать

Роли: любая складская. **200** — файл с исходным именем и типом.

---

## Перечисления

**`UserRole`** — `Admin`, `Storekeeper`, `Inspector`, `Packer`, `WarehouseManager`

> Работа передаётся по цепочке: кладовщик → досмотрщик → упаковщик. Перевыпуск QR,
> объединение в пул и завершение доп. упаковки доступны **только** роли `Packer`
> (и `Admin`). Роль погрузчика пока не заведена.

**`DeliveryStatus`** — `AwaitingArrival`, `Receiving`, `Received`, `Measuring`, `Measured`,
`Inspecting`, `Inspected`, `Shipped`

>  Все значения используются. Путь акта:
> `AwaitingArrival → Receiving → Received → Measuring → Measured → Inspecting → Inspected → Shipped`.
> `Measured` выставляется после обмера последней коробки, `Inspected` — после досмотра последней.

**`BoxStatus`** — `Planned`, `Received`, `Measured`, `AwaitingInspection`, `UnderInspection`,
`Inspected`, `Discrepancy`, `Pooled`, `Placed`, `Loaded`, `Shipped`, `Cancelled`,
`AwaitingPackaging`, `Packed`

> `AwaitingInspection` и `Inspected` не используются: после досмотра коробка сразу получает
> место и становится `Placed`, либо уходит в `AwaitingPackaging` / `Discrepancy`. Путь:
> `Received → Measured → UnderInspection → Placed | Discrepancy | AwaitingPackaging → Packed → Placed → Loaded → Shipped`.

**`BoxKind`** — `Single`, `Pool`

**`InspectionStatus`** — `InProgress`, `Completed`, `CompletedWithDiscrepancy`

**`DiscrepancyType`** — `BoxCountMismatch`, `QuantityMismatch`, `Damage`, `UnknownGoods`,
`WeightMismatch`, `Other`

> `BoxCountMismatch` и `WeightMismatch` создаются автоматически при закрытии приёмки и
> уходят в ERP, `QuantityMismatch` — при завершении досмотра (данные о количествах уходят
> в ERP внутри `InspectionCompleted`). `Damage`, `UnknownGoods` и `Other` заводятся вручную.

**`DiscrepancyStatus`** — `Open`, `Resolved`, `Rejected`

**`PhotoKind`** — `Product`, `BoxExterior`, `Discrepancy`, `Seal`, `LoadedVehicle`

**`ShipmentStatus`** — `Loading`, `Sealed`, `Departed`

**`BoxEventType`** — `Created`, `MarkingAssigned`, `MarkingReissued`, `Measured`,
`InspectionStarted`, `InspectionCompleted`, `DiscrepancyReported`, `ChestnyZnakApplied`,
`AddedToPool`, `RemovedFromPool`, `Placed`, `Loaded`, `Shipped`, `Cancelled`,
`SentToPackaging`, `Packed`, `ContentIdentified`

**`OutboxMessageType`** — `DeliveryReceived`, `BoxMeasured`, `InspectionCompleted`,
`DiscrepancyReported`, `ShipmentDeparted`, `StorageLocationRequested`

---

## Типичные экраны

### Список актов кладовщика

```
GET /api/deliveries
```

Сортировка уже правильная. Кнопка «взять в работу» → `POST /{id}/open`.
Блокировку показывать по `isLocked`, не по `lockedByLogin`.

Номера машины в списке нет — если он нужен, придётся запрашивать карточку каждого акта.

### Приёмка

```
POST /api/deliveries/{id}/open
POST /api/deliveries/{id}/close-receiving   { actualBoxCount, totalWeightKg, comment }
GET  /api/deliveries/{id}                    → boxes[] появились
```

### Маркировка

```
GET  /api/deliveries/{id}          → boxes[] без markingCode
POST /api/boxes/{boxId}/marking    { markingCode }
```

Выбирать артикул на этом экране не нужно: кладовщик не знает, что в коробке.

### Обмер по сканеру

```
GET  /api/boxes/by-code/{code}     → id
POST /api/boxes/{id}/dimensions    { lengthCm, widthCm, heightCm }
```

### Досмотр

```
POST /api/inspections/start                              { markingCode }
      → items[] = все позиции заявки как кандидаты
POST /api/inspections/{id}/identify                      { orderLineId }
      → items[] = одна позиция, план по штукам подставлен
POST /api/inspections/{id}/items/{itemId}/approve        { actualQuantity, comment }
POST /api/inspections/{id}/items/{itemId}/chestny-znak   { applied: true }
POST /api/photos                                          kind=Product, inspectionItemId
POST /api/inspections/{id}/acknowledge-packaging
POST /api/inspections/{id}/complete
```

Порядок важен:

- `identify` вызывается **до** любого `approve`, иначе `409 items_already_approved`;
- `complete` откажет без определения товара (`409 box_not_identified`) и если не всё
  подтверждено;
- `extraPackagingRequired` после `identify` относится к конкретному товару — это сигнал
  показать сообщение про доп. упаковку.

Экран выбора товара: список из `plannedLines` акта или из `items` до определения. Полезно
показывать `photoUrl`, `productNameRu` и `factoryArticle` — досмотрщик сверяет с тем, что
физически видит в коробке.

### Доп. упаковка

Если после `identify` пришло `extraPackagingRequired: true`, то после `complete` коробка
сама переходит в `AwaitingPackaging` — отдельно передавать её не нужно. Когда упаковщик
закончил:

```
POST /api/boxes/{id}/packaging-complete
```

Место на складе запросится автоматически, коробка станет `Placed` с заполненным
`storageLocation`.

Коробкам без доп. упаковки место запрашивается **автоматически при завершении досмотра** —
кладовщик сканирует QR и сразу видит, куда нести. Ручной
`POST /api/boxes/{id}/request-location` остаётся для перезапроса.

### Отгрузка

```
POST /api/shipments                       { vehicleNumber, driverName }
POST /api/shipments/{id}/load             { markingCode }        ← по каждой коробке
POST /api/shipments/{id}/seal             { sealNumber }
POST /api/photos                           kind=Seal, shipmentId
POST /api/shipments/{id}/depart
```

Фотография пломбы обязательна до `depart`, иначе `409 seal_photo_required`.

### Сквозной прогон

Весь процесс целиком, включая негативные проверки, прогоняется скриптом
[`scripts/smoke-test.ps1`](../scripts/smoke-test.ps1) — им же удобно сверять ожидания фронтенда.
