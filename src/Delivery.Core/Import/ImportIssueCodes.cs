namespace Delivery.Core.Import;

/// <summary>Машиночитаемые коды замечаний импорта (ImportIssue.Code).</summary>
public static class ImportIssueCodes
{
    public const string RequiredField = "required_field";
    public const string FieldTooLong = "field_too_long";
    public const string InvalidId = "invalid_id";

    public const string SlotNotFound = "slot_not_found";
    public const string CourierNotFound = "courier_not_found";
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
}
