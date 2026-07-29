using ImportTrade.Wms.Api.Dtos;
using ImportTrade.Wms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ImportTrade.Wms.Api.Controllers;

/// <summary>
/// Приём данных от ERP. Контракт не согласован — это рабочая заглушка,
/// позволяющая наполнить систему данными и проверить процесс вручную.
/// </summary>
[ApiController]
[Route("api/integration/erp")]
[AllowAnonymous] // ВРЕМЕННО. Нужен отдельный механизм доверия к ERP: подпись, mTLS или служебный токен.
public class ErpIntegrationController(IOrderIntakeService intake) : ControllerBase
{
    /// <summary>
    /// Вебхук ERP: заявка клиента. Идемпотентен по erpOrderId — повтор не создаёт дубль.
    /// </summary>
    [HttpPost("orders")]
    public async Task<IActionResult> UpsertOrder(ErpOrderWebhookRequest req, CancellationToken ct)
    {
        var id = await intake.HandleErpWebhookAsync(req, ct);
        return Ok(new { orderId = id });
    }
}
