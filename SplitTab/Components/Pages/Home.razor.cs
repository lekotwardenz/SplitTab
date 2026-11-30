using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace SplitTab.Components.Pages;

public partial class Home
{
    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private string _ledgerIdInput = string.Empty;
    private string LedgerIdInput
    {
        get => _ledgerIdInput;
        set
        {
            _ledgerIdInput = value;
            if (ShowLoadError && !string.IsNullOrWhiteSpace(value))
            {
                ShowLoadError = false;
            }
        }
    }

    private bool ShowLoadError { get; set; }

    // Create Ledger Modal State
    private bool IsCreateModalOpen { get; set; }
    private string NewLedgerTitle { get; set; } = string.Empty;
    private string SelectedCurrency { get; set; } = "PHP";
    private string NewMemberName { get; set; } = string.Empty;
    private string CreateModalError { get; set; } = string.Empty;
    private List<string> Members { get; } = new();

    private record FeatureItem(string Title, string Description, string ImagePath);
    private record WorkflowStep(string Title, string Description, string IconPath);
    private record CapabilityItem(string Label, string IconPath);
    private record CurrencyOption(string Code, string Label);

    private readonly List<CurrencyOption> SupportedCurrencies = new()
    {
        new("PHP", "PHP (₱)"),
        new("USD", "USD ($)"),
        new("EUR", "EUR (€)"),
        new("GBP", "GBP (£)"),
        new("JPY", "JPY (¥)"),
        new("SGD", "SGD (S$)"),
        new("AUD", "AUD (A$)")
    };

    private readonly List<FeatureItem> RealLifeFeatures = new()
    {
        new(
            "EASY SPLIT BILLING",
            "Divide restaurant receipts or group tabs evenly, assign exact itemized amounts per person, or split by custom percentages in seconds.",
            "images/Rectangle 9.png"
        ),
        new(
            "AUTO-TRACKED SUBSCRIPTIONS",
            "Log shared recurring plans like streaming services, Wi-Fi, or rent once so elapsed billing cycles update everyone's balance automatically.",
            "images/Rectangle 9_2.jpg"
        ),
        new(
            "INSTANT SHARED LEDGERS",
            "Open and share a live expense ledger in one click to log everyday errands with roommates or friends without creating an account.",
            "images/Rectangle 10.jpg"
        ),
        new(
            "STRESS-FREE SPLIT TRIPS",
            "Track who paid for hotels, gas, and meals throughout a trip, then simplify overlapping IOUs into the fewest possible transfers.",
            "images/Rectangle 11.jpg"
        )
    };

    private readonly List<WorkflowStep> WorkflowSteps = new()
    {
        new("Create & Share", "Start a ledger in one click and share the link with your group, no accounts or downloads needed.", "icons/step-share.svg"),
        new("Log Bills & Subscriptions", "Add one-off receipts (split evenly, itemized, or by percentage) and set recurring plans to accrue automatically.", "icons/step-receipt.svg"),
        new("Settle in Fewer Transfers", "SplitTab simplifies overlapping debts into the minimum number of peer-to-peer payments.", "icons/step-settle.svg")
    };

    private readonly List<CapabilityItem> Capabilities = new()
    {
        new("Instant Zero-Signup Ledgers", "icons/Group 23.svg"),
        new("Flexible Split Modes", "icons/fill.svg"),
        new("Auto-Accruing Subscriptions", "icons/money-recive.svg"),
        new("Smart Debt Simplification", "icons/receipt-edit.svg"),
        new("Member Balance Views & Filtering", "icons/balance-scale.svg"),
        new("Multi-Payer & Group Management", "icons/wavy-user.svg"),
        new("Settlement Tracking", "icons/Group 16.svg"),
        new("Shareable Ledger Access", "icons/elements.svg")
    };

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            try
            {
                await JS.InvokeVoidAsync(
                    "splitTabCarousel.sync",
                    "capabilitiesTrack",
                    "capabilitiesPrevBtn",
                    "capabilitiesNextBtn");
            }
            catch (JSException)
            {
                // Ignore if script has not yet initialized
            }
        }
    }

    private void LoadExistingLedger()
    {
        var raw = LedgerIdInput.Trim();
        if (string.IsNullOrWhiteSpace(raw))
        {
            ShowLoadError = true;
            return;
        }

        // Extract trailing segment if a full ledger URL was pasted
        var extractedId = raw.TrimEnd('/');
        var lastSlashIndex = extractedId.LastIndexOf('/');
        if (lastSlashIndex >= 0 && lastSlashIndex < extractedId.Length - 1)
        {
            extractedId = extractedId[(lastSlashIndex + 1)..];
        }

        ShowLoadError = false;
        Navigation.NavigateTo($"/ledger/{Uri.EscapeDataString(extractedId)}");
    }

    private void OpenCreateModal()
    {
        CreateModalError = string.Empty;
        IsCreateModalOpen = true;
    }

    private void CloseCreateModal()
    {
        IsCreateModalOpen = false;
        CreateModalError = string.Empty;
    }

    private void HandleModalKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Escape")
        {
            CloseCreateModal();
        }
    }

    private void HandleMemberInputKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Enter")
        {
            AddMember();
        }
    }

    private void AddMember()
    {
        var trimmed = NewMemberName.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return;
        }

        if (Members.Any(m => string.Equals(m, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            CreateModalError = $"\"{trimmed}\" is already in the list.";
            return;
        }

        Members.Add(trimmed);
        NewMemberName = string.Empty;
        CreateModalError = string.Empty;
    }

    private void RemoveMember(string member)
    {
        Members.Remove(member);
        CreateModalError = string.Empty;
    }

    private void SubmitNewLedger()
    {
        if (!string.IsNullOrWhiteSpace(NewMemberName))
        {
            AddMember();
        }

        if (string.IsNullOrWhiteSpace(NewLedgerTitle))
        {
            CreateModalError = "Give your group tab a name to get started.";
            return;
        }

        if (Members.Count < 2)
        {
            CreateModalError = "Add at least 2 members to split expenses.";
            return;
        }

        var encodedTitle = Uri.EscapeDataString(NewLedgerTitle.Trim());
        var encodedMembers = Uri.EscapeDataString(string.Join(",", Members));
        IsCreateModalOpen = false;

        Navigation.NavigateTo($"/ledger/new?title={encodedTitle}&currency={SelectedCurrency}&members={encodedMembers}");
    }
}