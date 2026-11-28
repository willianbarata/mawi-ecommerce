namespace Orbe.Modules.Foodservice.Contracts;

public static class FoodserviceModuleInfo
{
    public const string Code = "foodservice";
    public const string Schema = "foodservice";
}

/// <summary>Permissões do cardápio digital, delivery e painel de pedidos (docs/31).</summary>
public static class FoodservicePermissions
{
    public const string SettingsManage = "foodservice.settings.manage";
    public const string MenuManage = "foodservice.menu.manage";
    public const string DeliveryManage = "foodservice.delivery.manage";
    public const string OrdersRead = "foodservice.orders.read";
    public const string OrdersManage = "foodservice.orders.manage";

    /// <summary>App do entregador: só as próprias entregas (papel Entregador).</summary>
    public const string DeliveriesOwn = "foodservice.deliveries.own";
}

/// <summary>Canal "orders" do hub de tempo real (docs/31 §9).</summary>
public static class FoodserviceRealtime
{
    public const string Channel = "orders";
    public const string OrderNew = "order.new";
    public const string OrderUpdated = "order.updated";
    public const string OrderUnaccepted = "order.unaccepted";
}
