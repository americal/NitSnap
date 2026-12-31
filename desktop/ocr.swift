// Text recognition with the engine built into macOS: nitsnap-ocr FILE prints the text.
import AppKit
import CoreML
import Vision

func note(_ s: String) { FileHandle.standardError.write((s + "\n").data(using: .utf8)!) }

guard CommandLine.arguments.count > 1, let image = NSImage(contentsOfFile: CommandLine.arguments[1]),
      let picture = image.cgImage(forProposedRect: nil, context: nil, hints: nil) else { note("no picture"); exit(2) }

/// The exact engine guesses the language; if it finds nothing, it gets the list; then it works on the processor only,
/// because some computers (virtual ones, for example) have no neural chip. The simple engine is the last try.
struct Way { let name: String; let level: VNRequestTextRecognitionLevel; let guess: Bool; let cpu: Bool }
let ways = [Way(name: "exact", level: .accurate, guess: true, cpu: false), Way(name: "exact, listed languages", level: .accurate, guess: false, cpu: false),
            Way(name: "exact, processor only", level: .accurate, guess: false, cpu: true), Way(name: "simple", level: .fast, guess: false, cpu: true)]

func read(_ way: Way) throws -> [VNRecognizedTextObservation] {
    let request = VNRecognizeTextRequest()
    request.recognitionLevel = way.level
    request.usesLanguageCorrection = true
    let known = (try? request.supportedRecognitionLanguages()) ?? []
    request.recognitionLanguages = ["ru-RU", "en-US", "uk-UA"].filter { known.contains($0) }
    request.automaticallyDetectsLanguage = way.guess
    if way.cpu {
        if #available(macOS 14.0, *) {
            for (stage, devices) in try request.supportedComputeStageDevices {
                for device in devices { if case .cpu = device { request.setComputeDevice(device, for: stage) } }
            }
        } else { request.usesCPUOnly = true }
    }
    try VNImageRequestHandler(cgImage: picture, options: [:]).perform([request])
    return request.results ?? []
}

var found: [VNRecognizedTextObservation] = []
var failure: String?
for way in ways {
    do { found = try read(way); failure = nil } catch { failure = "\(error)" }
    if !found.isEmpty { if way.name != ways[0].name { note("used: \(way.name)") }; break }
    note("\(way.name): \(failure ?? "nothing found")")
}
if found.isEmpty, let failure { note(failure); exit(1) }

// Pieces on the same height are one line.
struct Piece { let text: String; let box: CGRect }
var lines: [[Piece]] = []
let pieces = found.compactMap { r in r.topCandidates(1).first.map { Piece(text: $0.string, box: r.boundingBox) } }
for p in pieces.sorted(by: { $0.box.midY > $1.box.midY }) {
    if let last = lines.last?.first, abs(last.box.midY - p.box.midY) < min(last.box.height, p.box.height) / 2 { lines[lines.count - 1].append(p) } else { lines.append([p]) }
}
print(lines.map { $0.sorted { $0.box.minX < $1.box.minX }.map(\.text).joined(separator: " ") }.joined(separator: "\n"))
