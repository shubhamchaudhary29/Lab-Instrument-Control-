// Plate reader protocol, version 1 (see docs/PROTOCOL.md).
// Plain C++: no Arduino headers, no heap, no String. Runs on the Uno and on a PC.
#pragma once
#include <stddef.h>
#include <stdint.h>

const size_t kMaxFrame = 120;            // bytes, including "\r\n"
const size_t kMaxLine = kMaxFrame - 2;   // bytes, without "\r\n"

// A light reading is the sum of 64 ADC samples, so 0 to 64 * 1023.
const uint8_t kSamples = 64;
const uint32_t kMinBlank = 100UL * kSamples;    // darker than this: lamp is off
const uint32_t kSaturated = 1020UL * kSamples;  // ADC is at its top end

// The two things the protocol needs from the board. Tests pass fakes.
struct Sensors {
  uint32_t (*light)();             // sum of kSamples ADC samples
  int16_t (*temperatureTenths)();  // 245 means 24.5 C
};

struct Reader {
  Sensors sensors;
  uint32_t blank;       // I0, the light with nothing in the way
  uint16_t wavelength;  // nm, 0 means not set
  bool fault;           // stays set until RESET
  char line[kMaxLine + 1];  // one spare byte for '\r'
  size_t length;
  bool overlong;
};

void readerInit(Reader& r, Sensors sensors);

// Stores the current light level as the blank (I0).
void takeBlank(Reader& r);

// Give it every received byte. Returns the reply length when a frame ended and
// `reply` holds an answer, otherwise 0. `reply` needs kMaxFrame + 1 bytes.
size_t feedByte(Reader& r, char c, char* reply);

uint16_t crc16(const char* data, size_t length);

// A = log10(blank / light) in thousandths, clamped to 0..4000.
uint16_t absorbanceMilli(uint32_t blank, uint32_t light);
