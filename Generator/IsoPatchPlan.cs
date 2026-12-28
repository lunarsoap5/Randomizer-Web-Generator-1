using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TPRandomizer
{
    // These DTOs deliberately do not depend on the legacy fcSettings bit layout.
    public sealed record IsoRgba(byte R, byte G, byte B, byte A = 255);

    public enum IsoRecolorMode
    {
        SelectedIndex,
        SharedImageGroup,
        MatchingTextureName,
    }

    public enum IsoRecolorType
    {
        Greyscale,
        Palette,
        Hue,
        Material,
    }

    public enum IsoStageItemField
    {
        ChestItem,
        ActorParam3,
    }

    public sealed record IsoStageItemBinding(
        int CheckId,
        string FilePath,
        string DataBlock,
        string ID,
        IsoStageItemField Field
    );

    // Render must return final BMG text lines (including intentionally authored control codes).
    // The function is server code, not sent by the client and not serialized.
    public sealed record IsoMessageBinding(
        int CheckId,
        string FilePath,
        string Index,
        Func<int, string[]> Render
    );

    public sealed record IsoPatchSections(
        string CosmeticsJson,
        string DzxJson,
        string BmgJson,
        int CosmeticOperations,
        int DzxOperations,
        int BmgOperations
    );

    public sealed class IsoPatchPlan
    {
        // Keep operation order; do not group non-contiguous changes by archive.
        public IsoCosmeticPlan Cosmetics { get; } = new();
        public IsoDzxPlan Stages { get; } = new();
        public IsoBmgPlan Messages { get; } = new();

        public void AddTexture(
            string archive,
            string member,
            uint index,
            IsoRecolorType type,
            IsoRgba newColor,
            IsoRgba oldColor = null,
            int tolerance = 0,
            IsoRecolorMode mode = IsoRecolorMode.SelectedIndex
        )
        {
            Cosmetics.Add(
                archive,
                new IsoCosmeticOption(member, index, type, newColor, oldColor, tolerance, mode)
            );
        }

        public void AddStageItem(
            IsoStageItemBinding binding,
            IReadOnlyDictionary<int, int> placements
        )
        {
            Stages.AddItem(binding, placements);
        }

        public void AddMessage(IsoMessageBinding binding, IReadOnlyDictionary<int, int> placements)
        {
            if (!placements.TryGetValue(binding.CheckId, out int item) || item < 0 || item > 255)
                throw new InvalidDataException("Missing or invalid message item placement.");
            if (binding.Render == null)
                throw new InvalidDataException("Missing message renderer.");
            AddMessageText(binding.FilePath, binding.Index, binding.Render(item));
        }

        // Future hints or other resolved text need not be tied to an item placement.
        public void AddMessageText(string filePath, string messageIndex, string[] text)
        {
            Messages.AddLegacyText(filePath, messageIndex, text);
        }

        public IsoPatchSections Build()
        {
            return new(
                Cosmetics.BuildJson(),
                Stages.BuildJson(),
                Messages.BuildJson(),
                Cosmetics.OperationCount,
                Stages.OperationCount,
                Messages.OperationCount
            );
        }
    }
}
