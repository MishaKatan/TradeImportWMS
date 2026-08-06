namespace ImportTrade.Wms.Api.Common;

/// <summary>Имена ролей для атрибутов [Authorize(Roles = ...)]. Должны совпадать с UserRole.</summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Storekeeper = "Storekeeper";
    public const string Inspector = "Inspector";
    public const string WarehouseManager = "WarehouseManager";
    public const string Packer = "Packer";

    public const string StorekeeperOrAdmin = $"{Storekeeper},{Admin}";
    public const string InspectorOrAdmin = $"{Inspector},{Admin}";
    public const string PackerOrAdmin = $"{Packer},{Admin}";

    /// <summary>Просмотр складских данных доступен всем, кто работает на складе.</summary>
    public const string AnyWarehouse = $"{Storekeeper},{Inspector},{Packer},{WarehouseManager},{Admin}";
}
