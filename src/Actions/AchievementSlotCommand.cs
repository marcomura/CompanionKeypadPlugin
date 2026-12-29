namespace Loupedeck.CompanionKeypadPlugin
{
    using System;

    using SlotKind = Loupedeck.CompanionKeypadPlugin.CompanionKeypadPlugin.SlotKind;

    public class AchievementSlotCommand : PluginDynamicCommand
    {
        public AchievementSlotCommand()
            : base()
        {
            for (var i = 1; i <= 9; i++)
            {
                this.AddParameter(
                    name: $"slot_{i}",
                    displayName: $"Slot {i}",
                    groupName: "Steam Keypad");
            }
        }

        protected override Boolean OnLoad()
        {
            if (CompanionKeypadPlugin.Instance != null)
            {
                CompanionKeypadPlugin.Instance.AchievementsUpdated += this.OnAchievementsUpdated;
                this.OnAchievementsUpdated();
            }
            return true;
        }

        protected override Boolean OnUnload()
        {
            if (CompanionKeypadPlugin.Instance != null)
            {
                CompanionKeypadPlugin.Instance.AchievementsUpdated -= this.OnAchievementsUpdated;
            }
            return true;
        }

        private void OnAchievementsUpdated()
        {
            for (var i = 1; i <= 9; i++)
            {
                var slot = CompanionKeypadPlugin.Instance?.GetSlotView(i - 1);
                var label = slot?.Label ?? String.Empty;

                this.RemoveParameter($"slot_{i}");
                this.AddParameter(
                    name: $"slot_{i}",
                    displayName: label,
                    groupName: "Steam Keypad");
                this.ActionImageChanged($"slot_{i}");
            }
        }

        protected override void RunCommand(String actionParameter)
        {
            var index = ParseSlotIndex(actionParameter);
            CompanionKeypadPlugin.Instance?.HandleSlotPressed(index);
        }

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            var index = ParseSlotIndex(actionParameter);
            var slot = CompanionKeypadPlugin.Instance?.GetSlotView(index);
            return slot?.Label ?? String.Empty;
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var index = ParseSlotIndex(actionParameter);
            var slot = CompanionKeypadPlugin.Instance?.GetSlotView(index);

            if (slot != null)
            {
                if (slot.Kind == SlotKind.SetupSlot)
                {
                    using var setupBadge = new BitmapBuilder(imageSize);
                    setupBadge.Clear(new BitmapColor(24, 28, 38));
                    setupBadge.DrawText($"{index + 1}", BitmapColor.White, 30);
                    return setupBadge.ToImage();
                }

                if (slot.Kind == SlotKind.SetupConfirm)
                {
                    using var confirmBadge = new BitmapBuilder(imageSize);
                    confirmBadge.Clear(new BitmapColor(22, 88, 52));
                    var w = confirmBadge.Width;
                    var h = confirmBadge.Height;
                    confirmBadge.DrawText("\u2713", 0, (Int32)(h * 0.12), w, (Int32)(h * 0.36), BitmapColor.White, 24);
                    confirmBadge.DrawText("START", 0, (Int32)(h * 0.46), w, (Int32)(h * 0.30), BitmapColor.White, 14);
                    return confirmBadge.ToImage();
                }

                if ((slot.Kind == SlotKind.Achievement || slot.Kind == SlotKind.GameLaunch || slot.Kind == SlotKind.SteamApp) &&
                    slot.ImageBytes != null && slot.ImageBytes.Length > 0)
                {
                    try
                    {
                        return BitmapImage.FromArray(slot.ImageBytes);
                    }
                    catch
                    {
                    }
                }

                if (slot.Kind == SlotKind.SteamApp)
                {
                    using var steamBadge = new BitmapBuilder(imageSize);
                    steamBadge.Clear(new BitmapColor(23, 26, 33));
                    steamBadge.DrawText("STEAM", BitmapColor.White, 18);
                    return steamBadge.ToImage();
                }

                if (slot.Kind == SlotKind.GameLaunch)
                {
                    using var gameBadge = new BitmapBuilder(imageSize);
                    gameBadge.Clear(new BitmapColor(28, 34, 44));
                    var shortTitle = slot.Label.Length > 14 ? slot.Label.Substring(0, 14) : slot.Label;
                    gameBadge.DrawText(shortTitle, BitmapColor.White, 14);
                    return gameBadge.ToImage();
                }

                if (slot.Kind == SlotKind.HiddenSummary)
                {
                    using var badge = new BitmapBuilder(imageSize);
                    badge.Clear(new BitmapColor(24, 28, 38));
                    badge.DrawText($"+{slot.HiddenCount}", BitmapColor.White, 28);
                    return badge.ToImage();
                }

                if (slot.Kind == SlotKind.PrevPage)
                {
                    using var badge = new BitmapBuilder(imageSize);
                    badge.Clear(new BitmapColor(24, 28, 38));
                    var w = badge.Width;
                    var h = badge.Height;
                    var pageText = $"{slot.PageNumber}/{slot.TotalPages}";
                    badge.DrawText(pageText, 0, (Int32)(h * 0.14), w, (Int32)(h * 0.32), BitmapColor.White, 16);
                    badge.DrawText("<-", 0, (Int32)(h * 0.42), w, (Int32)(h * 0.36), BitmapColor.White, 22);
                    return badge.ToImage();
                }

                if (slot.Kind == SlotKind.NextPage || slot.Kind == SlotKind.FirstPage)
                {
                    using var badge = new BitmapBuilder(imageSize);
                    badge.Clear(new BitmapColor(24, 28, 38));
                    var w = badge.Width;
                    var h = badge.Height;
                    var pageText = $"{slot.PageNumber}/{slot.TotalPages}";
                    var arrow = slot.Kind == SlotKind.FirstPage ? "\u21A9" : "->";
                    badge.DrawText(pageText, 0, (Int32)(h * 0.14), w, (Int32)(h * 0.32), BitmapColor.White, 16);
                    badge.DrawText(arrow, 0, (Int32)(h * 0.42), w, (Int32)(h * 0.36), BitmapColor.White, 22);
                    return badge.ToImage();
                }
            }

            using var blank = new BitmapBuilder(imageSize);
            blank.Clear(BitmapColor.Black);
            return blank.ToImage();
        }

        private static Int32 ParseSlotIndex(String actionParameter)
        {
            if (!String.IsNullOrEmpty(actionParameter) &&
                actionParameter.StartsWith("slot_", StringComparison.OrdinalIgnoreCase) &&
                Int32.TryParse(actionParameter.Substring(5), out var slotNum))
            {
                return Math.Clamp(slotNum - 1, 0, 8);
            }
            return 0;
        }
    }
}
