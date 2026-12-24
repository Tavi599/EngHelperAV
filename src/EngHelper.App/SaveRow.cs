using System.ComponentModel;
using EngHelper.Core;

namespace EngHelper.App;

/// <summary>A meaning in the result window that can be saved to the vocabulary.</summary>
public sealed class SaveRow(string term, string written, Meaning meaning, bool isSaved) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Term { get; } = term;

    public string Written { get; } = written;

    public string Translation => meaning.Translations;

    public string PartOfSpeech => meaning.PartOfSpeech;

    public string Sense => meaning.Sense;

    public string Mark => IsSaved ? "✓" : "＋";

    public string Action => IsSaved ? "Уже у словнику" : $"Зберегти до словника: {Term}, {Translation}";

    public bool CanSave => !IsSaved;

    public bool IsSaved
    {
        get => isSaved;
        set
        {
            isSaved = value;
            // An empty name means that all properties have changed.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
        }
    }
}

public sealed record WordRow(string Term, IReadOnlyList<SaveRow> Meanings);
