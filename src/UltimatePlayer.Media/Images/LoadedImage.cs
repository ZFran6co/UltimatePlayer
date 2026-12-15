using System.Windows.Media.Imaging;

namespace UltimatePlayer.Media.Images;

/// <summary>Image décodée, prête à afficher (gelée : utilisable depuis n'importe quel thread).</summary>
/// <param name="Bitmap">Pixels décodés, orientation EXIF déjà appliquée.</param>
/// <param name="NaturalWidth">Largeur réelle de l'image en pixels (orientation appliquée).</param>
/// <param name="NaturalHeight">Hauteur réelle de l'image en pixels (orientation appliquée).</param>
/// <param name="IsReduced">Décodée à la taille d'affichage : à recharger en pleine résolution si l'on zoome.</param>
/// <param name="Decoder">« WIC » ou « SkiaSharp ».</param>
public sealed record LoadedImage(BitmapSource Bitmap, int NaturalWidth, int NaturalHeight, bool IsReduced, string Decoder);

/// <summary>Format reconnu mais impossible à décoder sur cet ordinateur (codec absent).</summary>
public sealed class UnsupportedImageException(string message, Exception? inner = null) : Exception(message, inner);
