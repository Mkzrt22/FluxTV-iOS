import CoreImage.CIFilterBuiltins
import SwiftUI

/// QR code net, sur sa marge blanche.
struct QRCode: View {
    let text: String
    var size: CGFloat = 180

    var body: some View {
        Group {
            if let image = Self.image(text) {
                Image(decorative: image, scale: 1).interpolation(.none).resizable().scaledToFit()
            } else {
                Color.white
            }
        }
        .padding(Theme.s(size * 0.07))
        .frame(width: Theme.s(size), height: Theme.s(size))
        .background(RoundedRectangle(cornerRadius: Theme.s(18), style: .continuous).fill(Color.white))
        .accessibilityElement()
        .accessibilityLabel(T("QR code à ouvrir sur ton téléphone", "QR code to open on your phone"))
    }

    private static func image(_ text: String) -> CGImage? {
        let filter = CIFilter.qrCodeGenerator()
        filter.message = Data(text.utf8)
        filter.correctionLevel = "M"
        return filter.outputImage.flatMap { CIContext().createCGImage($0, from: $0.extent) }
    }
}
