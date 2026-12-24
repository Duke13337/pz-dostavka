namespace Delivery.Core.Import;

/// <summary>Машиночитаемые коды замечаний импорта (ImportIssue.Code).</summary>
public static class ImportIssueCodes
{
    public const string RequiredField = "required_field";
    public const string FieldTooLong = "field_too_long";
    public const string InvalidId = "invalid_id";

    public const string SlotNotFound = "slot_not_found";
    public const string CourierNotFound = "courier_not_found";
    public const string OrderNotFound = "order_not_found";
    public const string SlotFull = "slot_full";
    public const string CourierFull = "courier_full";
    public const string CourierOverlap = "courier_overlap";
    public const string CourierZoneMismatch = "courier_zone_mismatch";
    public const string OrderZoneMismatch = "order_zone_mismatch";
    public const string WeightInvalid = "weight_invalid";
    public const string AmountInvalid = "amount_invalid";
    public const string StatusInvalid = "status_invalid";

    public const string SlotDateInvalid = "slot_date_invalid";
    public const string SlotTimeInvalid = "slot_time_invalid";
    public const string SlotTimeRangeInvalid = "slot_time_range_invalid";
    public const string SlotCapacityInvalid = "slot_capacity_invalid";
    public const string DuplicateSlotId = "duplicate_slot_id";
    public const string DuplicateOrderId = "duplicate_order_id";

    public const string CourierCapacityInvalid = "courier_capacity_invalid";
    public const string DuplicateCourierId = "duplicate_courier_id";

    public const string InvalidIp = "invalid_ip";
    public const string DuplicateIp = "duplicate_ip";
    public const string IpRoleInvalid = "ip_role_invalid";
    public const string IpTtlInvalid = "ip_ttl_invalid";

    /// <summary>Человекочитаемое название вида замечания для отчёта импорта.</summary>
    public static string Describe(string code) => code switch
    {
        SlotFull => "Слот заполнен",
        CourierFull => "Курьер полностью загружен",
        CourierOverlap => "Курьер занят: пересечение окон",
        CourierZoneMismatch => "Зона курьера не совпадает с зоной слота",
        OrderZoneMismatch => "Зона заказа не совпадает с зоной слота",
        SlotNotFound => "Слот не найден",
        CourierNotFound => "Курьер не найден",
        OrderNotFound => "Заказ не найден",
        WeightInvalid => "Некорректный вес",
        AmountInvalid => "Некорректная сумма",
        StatusInvalid => "Недопустимый статус",
        RequiredField => "Не заполнено обязательное поле",
        FieldTooLong => "Слишком длинное значение",
        InvalidId => "Некорректный формат идентификатора",
        DuplicateSlotId => "Дубль слота",
        DuplicateOrderId => "Дубль заказа",
        DuplicateCourierId => "Дубль курьера",
        SlotDateInvalid => "Некорректная дата слота",
        SlotTimeInvalid => "Некорректное время слота",
        SlotTimeRangeInvalid => "Конец слота не позже начала",
        SlotCapacityInvalid => "Некорректная вместимость слота",
        CourierCapacityInvalid => "Некорректная вместимость курьера",
        InvalidIp => "Некорректный IPv4-адрес",
        DuplicateIp => "Дубль IP-адреса",
        IpRoleInvalid => "Недопустимая роль IP-адреса",
        IpTtlInvalid => "Некорректный TTL",
        _ => code,
    };
}
