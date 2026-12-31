// Text recognition with the engine built into macOS: nitsnap-ocr FILE prints the text.
import AppKit
import Vision

guard CommandLine.arguments.count > 1, let image = NSImage(contentsOfFile: CommandLine.arguments[1]),
      let picture = image.cgImage(forProposedRect: nil, context: nil, hints: nil) else {
    FileHandle.standardError.write("no picture\n".data(using: .utf8)!); exit(2)
}
let request = VNRecognizeTextRequest()
request.recognitionLevel = .accurate
request.usesLanguageCorrection = true
let known = (try? request.supportedRecognitionLanguages()) ?? []
request.recognitionLanguages = ["ru-RU", "en-US", "uk-UA"].filter { known.contains($0) }
request.automaticallyDetectsLanguage = true
do {
    let handler = VNImageRequestHandler(cgImage: picture, options: [:])
    try handler.perform([request])
    if (request.results ?? []).isEmpty { // nothing found while guessing the language: try the listed ones
        request.automaticallyDetectsLanguage = false
        try handler.perform([request])
    }
} catch {
    FileHandle.standardError.write("\(error.localizedDescription)\n".data(using: .utf8)!); exit(1)
}
// Pieces on the same height are one line.
struct Piece { let text: String; let box: CGRect }
var lines: [[Piece]] = []
let pieces = (request.results ?? []).compactMap { r in r.topCandidates(1).first.map { Piece(text: $0.string, box: r.boundingBox) } }
for p in pieces.sorted(by: { $0.box.midY > $1.box.midY }) {
    if let last = lines.last?.first, abs(last.box.midY - p.box.midY) < min(last.box.height, p.box.height) / 2 { lines[lines.count - 1].append(p) } else { lines.append([p]) }
}
print(lines.map { $0.sorted { $0.box.minX < $1.box.minX }.map(\.text).joined(separator: " ") }.joined(separator: "\n"))
