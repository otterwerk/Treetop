using Avalonia.Controls;
using Avalonia.Threading;
using Treetop.Core;

namespace Treetop;

/// <summary>Fields that drop down what Azure DevOps has, narrow it as you type and take your own text.</summary>
internal sealed partial class MainWindow
{
    private readonly Dictionary<(object, string, string), Task<IReadOnlyList<string>>> _offers = [];

    /// <summary>What the shown product's source offers, asked once. Nothing when it can't be asked.</summary>
    private Func<Task<IReadOnlyList<string>>> Offer(string kind, string of, Func<IBuildSource, CancellationToken, Task<IReadOnlyList<string>>> ask)
    {
        var bench = _bench;
        return () => bench.Source is { } source ? Once((source, kind, of), () => ask(source, CancellationToken.None)) : Nothing;
    }

    private Task<IReadOnlyList<string>> OfferProjects(Product product)
    {
        var organization = _grove.Setup.OrganizationOf(product);
        return organization.Length > 0 && _access.Read(new(_grove.Setup.TokenFrom, organization)) is { } secret
            ? Once((_access, "projects", organization + secret.GetHashCode()), () => _access.Projects(organization, secret))
            : Nothing;
    }

    private static Task<IReadOnlyList<string>> Nothing => Task.FromResult<IReadOnlyList<string>>([]);

    private Task<IReadOnlyList<string>> Once((object, string, string) key, Func<Task<IReadOnlyList<string>>> ask)
    {
        if (_offers.TryGetValue(key, out var known) && !known.IsFaulted)
            return known;
        return _offers[key] = Quietly(ask);

        // A list that can't be had leaves a field to type into. Connecting and checking say what is wrong.
        static async Task<IReadOnlyList<string>> Quietly(Func<Task<IReadOnlyList<string>>> ask)
        {
            try
            {
                return await ask();
            }
            catch (AzureException)
            {
                return [];
            }
            catch (ArgumentException)
            {
                return [];
            }
        }
    }

    /// <param name="onlyListed">Text that isn't in the list is taken back on leaving the field.</param>
    private AutoCompleteBox Suggest(string name, string text, Action<string> set, double width, Func<Task<IReadOnlyList<string>>> offer, bool onlyListed = false)
    {
        var bench = _bench;
        var box = new AutoCompleteBox
        {
            Name = name,
            Text = text,
            Width = width,
            MinimumPrefixLength = 0,
            FilterMode = AutoCompleteFilterMode.None,
        };
        IReadOnlyList<string> offered = [];
        var kept = text;
        var typed = false;
        box.TextChanged += (_, _) =>
        {
            var value = box.Text ?? "";
            if (value == kept)
                return;
            // Opening shows everything, and typing narrows it.
            typed = true;
            box.FilterMode = AutoCompleteFilterMode.ContainsOrdinal;
            if (onlyListed && offered.Count > 0 && !offered.Contains(value))
                return;
            kept = value;
            set(value);
            bench.Edited();
        };
        box.GotFocus += async (_, _) =>
        {
            if (!typed)
                box.FilterMode = AutoCompleteFilterMode.None;
            offered = await offer();
            box.ItemsSource = offered;
            if (box.IsKeyboardFocusWithin && offered.Count > 0)
                Dispatcher.UIThread.Post(() =>
                {
                    box.PopulateComplete();
                    box.IsDropDownOpen = true;
                });
        };
        box.LostFocus += (_, _) =>
        {
            if (box.IsKeyboardFocusWithin || box.IsDropDownOpen)
                return;
            typed = false;
            if (onlyListed && box.Text != kept)
                box.Text = kept;
        };
        return box;
    }
}
