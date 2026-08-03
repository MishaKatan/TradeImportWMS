<#
.SYNOPSIS
    Сквозной сценарий склада: приёмка -> маркировка -> обмер -> досмотр -> отгрузка.

.DESCRIPTION
    Проходит весь процесс через curl и падает с понятным сообщением на первом же
    несоответствии. Дополнительно проверяет негативные сценарии (409 с кодом ошибки).

    Требуется чистая демо-база: приложение запущено с SeedDemoData=true, акт ORD-1042/1
    ещё не в работе. Для повторного прогона:
        docker compose down -v
        docker compose up -d --wait

.EXAMPLE
    pwsh scripts/smoke-test.ps1
    powershell -File scripts/smoke-test.ps1 -BaseUrl http://localhost:5000
#>
[CmdletBinding()]
param(
    [string]$BaseUrl = 'http://localhost:5000',
    [string]$ActNumber = 'ALINA-2026-06-19-YIWU/1',
    [string]$MarkingCode = 'BOX-0001',
    [string]$Password = 'Passw0rd!',
    # Имя контейнера postgres для проверки outbox. Пустая строка — проверку пропустить.
    [string]$PgContainer = 'wms-backend1-postgres-1'
)

$ErrorActionPreference = 'Stop'
$script:StepNo = 0

function Step([string]$title) {
    $script:StepNo++
    Write-Host ''
    Write-Host ("[{0}] {1}" -f $script:StepNo, $title) -ForegroundColor Cyan
}

function Ok([string]$message) {
    Write-Host ("      ok  {0}" -f $message) -ForegroundColor Green
}

function Fail([string]$message) {
    Write-Host ''
    Write-Host ("ПРОВАЛ на шаге {0}: {1}" -f $script:StepNo, $message) -ForegroundColor Red
    exit 1
}

function Assert([bool]$condition, [string]$message) {
    if (-not $condition) { Fail $message }
    Ok $message
}

<#
    Единая обёртка над curl. Возвращает разобранное тело ответа.
    -Expect     ожидаемый HTTP-код
    -ExpectCode ожидаемый код ошибки из problem+json (для негативных сценариев)
#>
function Api {
    param(
        [Parameter(Mandatory)][string]$Method,
        [Parameter(Mandatory)][string]$Path,
        $Body = $null,
        [string]$Token = $null,
        [int]$Expect = 200,
        [string]$ExpectCode = $null,
        [string[]]$Form = $null,
        [string]$What = $null
    )

    $label = if ($What) { $What } else { "$Method $Path" }
    $outFile = [System.IO.Path]::GetTempFileName()
    $bodyFile = $null

    $curlArgs = @('-s', '-S', '-X', $Method, "$BaseUrl$Path", '-o', $outFile, '-w', '%{http_code}')
    if ($Token) { $curlArgs += @('-H', "Authorization: Bearer $Token") }

    if ($null -ne $Body) {
        $bodyFile = [System.IO.Path]::GetTempFileName()
        $json = $Body | ConvertTo-Json -Depth 10 -Compress
        [System.IO.File]::WriteAllText($bodyFile, $json, (New-Object System.Text.UTF8Encoding($false)))
        $curlArgs += @('-H', 'Content-Type: application/json', '--data-binary', "@$bodyFile")
    }

    if ($Form) { foreach ($f in $Form) { $curlArgs += @('-F', $f) } }

    $status = (& curl.exe @curlArgs) -join ''
    $raw = ''
    if (Test-Path $outFile) { $raw = [System.IO.File]::ReadAllText($outFile, [System.Text.Encoding]::UTF8) }

    Remove-Item $outFile -ErrorAction SilentlyContinue
    if ($bodyFile) { Remove-Item $bodyFile -ErrorAction SilentlyContinue }

    if ($status -notmatch '^\d+$') {
        Fail "$label : curl не смог обратиться к $BaseUrl. Приложение запущено?"
    }
    if ([int]$status -ne $Expect) {
        Fail "$label : ожидался HTTP $Expect, получен $status. Ответ: $raw"
    }

    $parsed = $null
    if ($raw.Trim()) {
        try { $parsed = $raw | ConvertFrom-Json } catch { $parsed = $null }
    }

    if ($ExpectCode) {
        $actualCode = if ($parsed) { $parsed.code } else { $null }
        if ($actualCode -ne $ExpectCode) {
            Fail "$label : ожидался код ошибки '$ExpectCode', получен '$actualCode'. Ответ: $raw"
        }
    }

    return $parsed
}

function Login([string]$login) {
    $r = Api POST '/api/auth/login' -Body @{ login = $login; password = $Password } -What "Логин $login"
    if (-not $r.accessToken) { Fail "Логин $login : в ответе нет accessToken" }
    Ok "$login вошёл, роль $($r.role)"
    return $r.accessToken
}

# Минимальный валидный JPEG 1x1 — фото пломбы.
function New-TestJpeg {
    $b64 = '/9j/4AAQSkZJRgABAQEASABIAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0a' +
           'HBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/wAALCAABAAEBAREA/8QAFAABAAAAAAAA' +
           'AAAAAAAAAAAACf/EABQQAQAAAAAAAAAAAAAAAAAAAAD/2gAIAQEAAD8AKp//2Q=='
    $path = Join-Path ([System.IO.Path]::GetTempPath()) 'wms-seal-test.jpg'
    [System.IO.File]::WriteAllBytes($path, [System.Convert]::FromBase64String($b64))
    return $path.Replace('\', '/')
}

Write-Host "Сквозной сценарий WMS: $BaseUrl" -ForegroundColor Yellow

# ---------------------------------------------------------------- 0. Доступность
Step 'Приложение отвечает'
$health = Api GET '/health' -What 'GET /health'
Assert ($health.status -eq 'ok') "/health вернул status=ok"

# ---------------------------------------------------------------- 1. Кладовщик
Step 'Логин под keeper'
$keeper = Login 'keeper'

# ---------------------------------------------------------------- 2. Список актов
Step "Поиск акта $ActNumber"
$list = Api GET '/api/deliveries' -Token $keeper
$delivery = @($list) | Where-Object { $_.actNumber -eq $ActNumber } | Select-Object -First 1
if (-not $delivery) {
    Fail "Акт $ActNumber не найден в списке. Нужна демо-база: appsettings.Development.json, SeedDemoData=true."
}
if ($delivery.status -ne 'AwaitingArrival') {
    Fail ("Акт {0} уже в статусе {1}. Сценарий рассчитан на чистую базу: docker compose down -v, затем docker compose up -d --wait." -f $ActNumber, $delivery.status)
}
$deliveryId = $delivery.id
Ok "акт $ActNumber найден, план $($delivery.plannedBoxCount) мест, статус $($delivery.status)"

# ---------------------------------------------------------------- 3. Взять в работу
Step 'Взять акт в работу'
Api POST "/api/deliveries/$deliveryId/open" -Token $keeper -Expect 204 -What 'POST open' | Out-Null
Ok 'акт взят в работу'

Step 'НЕГАТИВ: чужой пользователь не может открыть заблокированный акт'
$admin = Login 'admin'
Api POST "/api/deliveries/$deliveryId/open" -Token $admin -Expect 409 -ExpectCode 'delivery_locked' `
    -What 'POST open под admin' | Out-Null
Ok '409 delivery_locked'

# ---------------------------------------------------------------- 4. Закрыть приёмку
Step 'Закрыть акт: 16 мест при плане 15, вес 480 кг'
# Плановый вес акта: 355 кг по заявке на 20 мест, акт на 15 -> 266.25 кг.
# Берём вес в пределах допуска 2%, чтобы основной сценарий не порождал акт по весу:
# отдельная проверка расхождения по весу идёт ниже.
Api POST "/api/deliveries/$deliveryId/close-receiving" -Token $keeper -Expect 204 `
    -Body @{ actualBoxCount = 16; totalWeightKg = 268; comment = 'Приехало на одно место больше плана' } `
    -What 'POST close-receiving' | Out-Null
Ok 'акт закрыт, водителя можно отпускать'

$discr = Api GET "/api/deliveries/$deliveryId/discrepancies" -Token $keeper
$boxMismatch = @($discr) | Where-Object { $_.type -eq 'BoxCountMismatch' } | Select-Object -First 1
Assert ($null -ne $boxMismatch) 'акт о несоответствии по количеству мест создан автоматически'
Assert ($boxMismatch.plannedValue -eq 15 -and $boxMismatch.actualValue -eq 16) `
    "в акте зафиксировано план 15 / факт 16"

$weightMismatch = @($discr) | Where-Object { $_.type -eq 'WeightMismatch' }
Assert ($weightMismatch.Count -eq 0) 'вес в пределах допуска 2% — акта по весу нет'

# ---------------------------------------------------------------- 5. Карточки коробок
Step 'Проверить карточки коробок'
$detail = Api GET "/api/deliveries/$deliveryId" -Token $keeper
Assert (@($detail.boxes).Count -eq 16) "создано 16 карточек коробок"
Assert ([decimal]$detail.averageBoxWeightKg -eq [decimal]'16.75') `
    "средний вес места 16.75 кг (оценка 268/16, в базе не хранится)"

$boxes = @($detail.boxes)
$boxId = $boxes[0].id
$otherBoxId = $boxes[1].id

# ---------------------------------------------------------------- 6. Маркировка
Step "Присвоить код маркировки $MarkingCode"
Api POST "/api/boxes/$boxId/marking" -Token $keeper -Expect 204 `
    -Body @{ markingCode = $MarkingCode } -What 'POST marking' | Out-Null
Ok "код $MarkingCode присвоен"

Step 'НЕГАТИВ: занятый код нельзя присвоить второй коробке'
Api POST "/api/boxes/$otherBoxId/marking" -Token $keeper -Expect 409 -ExpectCode 'code_taken' `
    -Body @{ markingCode = $MarkingCode } -What 'POST marking (дубль кода)' | Out-Null
Ok '409 code_taken'

# ---------------------------------------------------------------- 7. Обмер
Step 'Обмер коробки 40x30x25'
Api POST "/api/boxes/$boxId/dimensions" -Token $keeper -Expect 204 `
    -Body @{ lengthCm = 40; widthCm = 30; heightCm = 25 } -What 'POST dimensions' | Out-Null

$box = Api GET "/api/boxes/$boxId" -Token $keeper
Assert ([decimal]$box.volumeM3 -eq [decimal]'0.03') "объём рассчитан как 0.03 м3 (получено $($box.volumeM3))"
Assert ($box.status -eq 'Measured') "статус коробки Measured"

# ---------------------------------------------------------------- 8. Досмотрщик
Step 'Логин под inspector'
$inspector = Login 'inspector'

# ---------------------------------------------------------------- 9. Начать досмотр
Step "Начать досмотр по коду $MarkingCode"
$ins = Api POST '/api/inspections/start' -Token $inspector `
    -Body @{ markingCode = $MarkingCode } -What 'POST inspections/start'
$insId = $ins.id
$items = @($ins.items)
Assert ($items.Count -gt 0) "открыт план по коробке: позиций $($items.Count)"

Step 'НЕГАТИВ: досмотр нельзя завершить с неподтверждёнными позициями'
Api POST "/api/inspections/$insId/complete" -Token $inspector -Expect 409 -ExpectCode 'items_not_approved' `
    -What 'POST complete (без подтверждений)' | Out-Null
Ok '409 items_not_approved'

# ---------------------------------------------------------------- 10. Подтвердить позиции
Step 'Подтвердить каждую позицию'
foreach ($item in $items) {
    $ins = Api POST "/api/inspections/$insId/items/$($item.id)/approve" -Token $inspector `
        -Body @{ actualQuantity = $item.plannedQuantity; comment = 'Соответствует плану' } `
        -What "approve $($item.productName)"
    Ok "позиция '$($item.productName)': план $($item.plannedQuantity) = факт $($item.plannedQuantity)"
}
$notApproved = @(@($ins.items) | Where-Object { -not $_.isApproved })
Assert ($notApproved.Count -eq 0) 'все позиции подтверждены'

# ---------------------------------------------------------------- 11. Честный знак
Step 'Нанести Честный знак там, где требуется'
$czItems = @(@($ins.items) | Where-Object { $_.chestnyZnakRequired })
if ($czItems.Count -eq 0) {
    Ok 'позиций с Честным знаком нет — шаг пропущен'
} else {
    foreach ($item in $czItems) {
        $ins = Api POST "/api/inspections/$insId/items/$($item.id)/chestny-znak" -Token $inspector `
            -Body @{ applied = $true } -What "chestny-znak $($item.productName)"
        Ok "Честный знак нанесён на '$($item.productName)'"
    }
}

# ---------------------------------------------------------------- 12. Доп. упаковка
Step 'Подтвердить доп. упаковку, если требуется'
if ($ins.extraPackagingRequired) {
    $ins = Api POST "/api/inspections/$insId/acknowledge-packaging" -Token $inspector `
        -What 'POST acknowledge-packaging'
    Assert ($ins.extraPackagingAcknowledged) 'доп. упаковка подтверждена'
} else {
    Ok 'доп. упаковка не требуется — шаг пропущен'
}

# ---------------------------------------------------------------- 13. Завершить досмотр
Step 'Завершить досмотр'
$ins = Api POST "/api/inspections/$insId/complete" -Token $inspector -What 'POST complete'
Assert ($ins.status -eq 'Completed') "досмотр завершён без расхождений (статус $($ins.status))"

# ---------------------------------------------------------------- 14-15. Отгрузка
Step 'Логин под keeper и создание отгрузки'
$keeper = Login 'keeper'
$shipment = Api POST '/api/shipments' -Token $keeper `
    -Body @{ vehicleNumber = '京B77777'; driverName = 'Чжан' } -What 'POST /api/shipments'
$shipmentId = $shipment.id
Ok "создана отгрузка $($shipment.shipmentNumber)"

Step "Погрузить коробку $MarkingCode"
$shipment = Api POST "/api/shipments/$shipmentId/load" -Token $keeper `
    -Body @{ markingCode = $MarkingCode } -What 'POST load'
Assert (@($shipment.boxes).Count -eq 1) 'коробка погружена в машину'

# ---------------------------------------------------------------- 16-17. Пломба
Step 'Опломбировать машину'
$shipment = Api POST "/api/shipments/$shipmentId/seal" -Token $keeper `
    -Body @{ sealNumber = 'SEAL-77123' } -What 'POST seal'
Assert ($shipment.status -eq 'Sealed' -and $shipment.sealNumber -eq 'SEAL-77123') 'пломба SEAL-77123 зафиксирована'

Step 'НЕГАТИВ: отправка без фотографии пломбы запрещена'
Api POST "/api/shipments/$shipmentId/depart" -Token $keeper -Expect 409 -ExpectCode 'seal_photo_required' `
    -What 'POST depart (без фото)' | Out-Null
Ok '409 seal_photo_required'

Step 'Загрузить фотографию пломбы'
$jpeg = New-TestJpeg
$photo = Api POST '/api/photos' -Token $keeper -What 'POST /api/photos' `
    -Form @("kind=Seal", "file=@$jpeg;type=image/jpeg", "shipmentId=$shipmentId")
Assert ($photo.kind -eq 'Seal') "фото пломбы загружено ($($photo.sizeBytes) байт)"

# ---------------------------------------------------------------- 18. Отправка
Step 'Отправить машину'
$shipment = Api POST "/api/shipments/$shipmentId/depart" -Token $keeper -What 'POST depart'
Assert ($shipment.status -eq 'Departed') 'отгрузка отправлена'

# ---------------------------------------------------------------- 19. Статус коробки
Step 'Проверить статус коробки'
$box = Api GET "/api/boxes/$boxId" -Token $keeper
Assert ($box.status -eq 'Shipped') "статус коробки Shipped"

# ---------------------------------------------------------------- 19b. Правило по весу
Step 'Расхождение по весу: груз принимаем, но сообщаем в ERP'
$weightOrder = Api POST '/api/integration/erp/orders' -What 'вебхук тестовой заявки' -Body @{
    erpOrderId = 'SMOKE-WEIGHT'
    clientName = 'ALINA'
    lines      = @(@{
        erpLineId = 'L1'; factoryArticle = 'SW-1'; productName = 'Тестовый товар'
        cartonCount = 4; unitsPerCarton = 10; cartonGrossWeightKg = 25
        requiresChestnyZnak = $false; requiresExtraPackaging = $false
    })
}
$wDelivery = Api POST '/api/deliveries' -Token $keeper -Expect 201 `
    -Body @{ orderId = $weightOrder.orderId; plannedBoxCount = 0 } -What 'акт под тестовую заявку'
Api POST "/api/deliveries/$($wDelivery.id)/open" -Token $keeper -Expect 204 -What 'open' | Out-Null

# План 4 x 25 = 100 кг, факт 112 кг — отклонение 12% при допуске 2%.
Api POST "/api/deliveries/$($wDelivery.id)/close-receiving" -Token $keeper -Expect 204 `
    -Body @{ actualBoxCount = 4; totalWeightKg = 112 } -What 'close-receiving с перевесом' | Out-Null

$wDetail = Api GET "/api/deliveries/$($wDelivery.id)" -Token $keeper
Assert (@($wDetail.boxes).Count -eq 4) 'груз принят на склад: карточки коробок созданы'

$wDiscr = Api GET "/api/deliveries/$($wDelivery.id)/discrepancies" -Token $keeper
$wm = @($wDiscr) | Where-Object { $_.type -eq 'WeightMismatch' } | Select-Object -First 1
Assert ($null -ne $wm) 'при отклонении 12% составлен акт WeightMismatch'

# ---------------------------------------------------------------- 20. Outbox
Step 'Проверить, что сообщения ушли в ERP через outbox'
if (-not $PgContainer) {
    Ok 'проверка outbox пропущена (-PgContainer пуст); смотрите строки "Outbox -> ERP" в логе приложения'
} else {
    $sql = "select type, case when processed_at is null then 'pending' else 'sent' end from outbox_messages order by id;"
    $rows = & docker exec $PgContainer psql -U postgres -d wms -t -A -F '|' -c $sql 2>$null
    if ($LASTEXITCODE -ne 0) {
        Ok "контейнер $PgContainer недоступен, проверка пропущена; смотрите строки 'Outbox -> ERP' в логе приложения"
    } else {
        $rows = @($rows | Where-Object { $_.Trim() })
        Assert ($rows.Count -gt 0) "в outbox записано сообщений: $($rows.Count)"
        foreach ($r in $rows) { Write-Host "          $r" -ForegroundColor DarkGray }
        # DeliveryReceived, BoxMeasured, InspectionCompleted, DiscrepancyReported, ShipmentDeparted
        $expected = @('1', '2', '3', '4', '5')
        $types = @($rows | ForEach-Object { $_.Split('|')[0] })
        $missing = @($expected | Where-Object { $types -notcontains $_ })
        Assert ($missing.Count -eq 0) `
            'в outbox есть DeliveryReceived, BoxMeasured, InspectionCompleted, DiscrepancyReported, ShipmentDeparted'
        # Фоновый обработчик просыпается раз в 5 секунд — даём ему время доставить всё.
        $deadline = (Get-Date).AddSeconds(20)
        do {
            $pending = & docker exec $PgContainer psql -U postgres -d wms -t -A `
                -c 'select count(*) from outbox_messages where processed_at is null;' 2>$null
            $pending = [int](($pending | Where-Object { $_.Trim() }) -join '')
            if ($pending -eq 0) { break }
            Start-Sleep -Seconds 2
        } while ((Get-Date) -lt $deadline)

        Assert ($pending -eq 0) 'все сообщения отправлены в ERP фоновым обработчиком (строки "Outbox -> ERP" в логе приложения)'
    }
}

Write-Host ''
Write-Host 'Сквозной сценарий пройден полностью.' -ForegroundColor Green
exit 0
