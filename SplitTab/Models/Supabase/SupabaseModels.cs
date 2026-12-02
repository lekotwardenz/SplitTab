using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace SplitTab.Models.Supabase;

[Table("ledgers")]
public class LedgerRecord : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("code")]
    public string Code { get; set; } = string.Empty;

    [Column("title")]
    public string Title { get; set; } = string.Empty;

    [Column("currency_code")]
    public string CurrencyCode { get; set; } = "PHP";

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }
}

[Table("ledger_members")]
public class LedgerMemberRecord : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("ledger_id")]
    public Guid LedgerId { get; set; }

    [Column("name")]
    public string Name { get; set; } = string.Empty;

    [Column("avatar_url")]
    public string? AvatarUrl { get; set; }

    [Column("joined_at")]
    public DateOnly JoinedAt { get; set; }
}

[Table("member_payment_handles")]
public class MemberPaymentHandleRecord : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("member_id")]
    public Guid MemberId { get; set; }

    [Column("platform_label")]
    public string PlatformLabel { get; set; } = string.Empty;

    [Column("handle_value")]
    public string HandleValue { get; set; } = string.Empty;
}

[Table("one_off_expenses")]
public class OneOffExpenseRecord : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("ledger_id")]
    public Guid LedgerId { get; set; }

    [Column("paid_by_member_id")]
    public Guid PaidByMemberId { get; set; }

    [Column("description")]
    public string Description { get; set; } = string.Empty;

    [Column("total_paid")]
    public decimal TotalPaid { get; set; }

    [Column("expense_date")]
    public DateOnly ExpenseDate { get; set; }

    [Column("note")]
    public string Note { get; set; } = string.Empty;

    [Column("split_mode")]
    public string SplitMode { get; set; } = "Equal";

    [Column("participant_member_ids")]
    public List<Guid> ParticipantMemberIds { get; set; } = new();

    private Dictionary<Guid, decimal> _participantShares = new();

    [Column("participant_shares")]
    public Dictionary<Guid, decimal> ParticipantShares
    {
        get => _participantShares;
        set => _participantShares = value ?? new();
    }
}

[Table("recurring_subscriptions")]
public class RecurringSubscriptionRecord : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("ledger_id")]
    public Guid LedgerId { get; set; }

    [Column("paid_by_member_id")]
    public Guid PaidByMemberId { get; set; }

    [Column("service_name")]
    public string ServiceName { get; set; } = string.Empty;

    [Column("per_cycle_amount")]
    public decimal PerCycleAmount { get; set; }

    [Column("billing_cadence")]
    public string BillingCadence { get; set; } = "Month";

    [Column("date_started")]
    public DateOnly DateStarted { get; set; }

    [Column("cycles_elapsed")]
    public int CyclesElapsed { get; set; } = 1;

    [Column("is_paused")]
    public bool IsPaused { get; set; }

    [Column("participant_member_ids")]
    public List<Guid> ParticipantMemberIds { get; set; } = new();
}

[Table("recorded_payments")]
public class RecordedPaymentRecord : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("ledger_id")]
    public Guid LedgerId { get; set; }

    [Column("from_member_id")]
    public Guid FromMemberId { get; set; }

    [Column("to_member_id")]
    public Guid ToMemberId { get; set; }

    [Column("amount")]
    public decimal Amount { get; set; }

    [Column("paid_at")]
    public DateTime PaidAt { get; set; }
}