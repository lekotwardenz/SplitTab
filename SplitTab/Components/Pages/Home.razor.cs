using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using SplitTab.Services;

namespace SplitTab.Components.Pages;

public partial class Home
{
    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private LedgerService LedgerService { get; set; } = default!;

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
    private string LoadErrorMessage { get; set; } = "Enter a ledger ID or paste a shared SplitTab link.";
    private bool IsLoadingLedger { get; set; }
    private bool IsCreatingLedger { get; set; }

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

    private async Task LoadExistingLedger()
    {
        if (IsLoadingLedger) return;

        var extractedCode = LedgerService.ExtractLedgerCode(LedgerIdInput);
        if (string.IsNullOrWhiteSpace(extractedCode))
        {
            LoadErrorMessage = "Enter a ledger ID or paste a shared SplitTab link.";
            ShowLoadError = true;
            return;
        }

        IsLoadingLedger = true;
        ShowLoadError = false;
        try
        {
            var ledger = await LedgerService.GetLedgerByCodeAsync(extractedCode);
            if (ledger is null)
            {
                LoadErrorMessage = $"No ledger found with ID \"{extractedCode}\".";
                ShowLoadError = true;
                return;
            }

            Navigation.NavigateTo($"/ledger/{Uri.EscapeDataString(ledger.Code)}");
        }
        catch (Exception)
        {
            LoadErrorMessage = "Unable to reach the ledger service. Please try again.";
            ShowLoadError = true;
        }
        finally
        {
            IsLoadingLedger = false;
        }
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

    private async Task SubmitNewLedger()
    {
        if (IsCreatingLedger) return;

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

        IsCreatingLedger = true;
        CreateModalError = string.Empty;
        try
        {
            var created = await LedgerService.CreateLedgerAsync(NewLedgerTitle, SelectedCurrency, Members);
            IsCreateModalOpen = false;
            Navigation.NavigateTo($"/ledger/{Uri.EscapeDataString(created.Code)}");
        }
        catch (Exception)
        {
            CreateModalError = "Unable to create ledger right now. Please try again.";
        }
        finally
        {
            IsCreatingLedger = false;
        }
    }
}