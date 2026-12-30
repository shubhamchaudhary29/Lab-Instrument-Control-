// PC tests for the firmware's protocol code. Run with `make`.
#include "protocol.h"

#include <stdio.h>
#include <stdlib.h>
#include <string>

static int checks = 0, failures = 0;
static uint32_t fakeLight;
static int16_t fakeTemperature;

static void check(bool ok, const char* what, int line) {
  checks++;
  if (!ok) {
    failures++;
    printf("FAIL line %d: %s\n", line, what);
  }
}
#define CHECK(x) check((x), #x, __LINE__)
#define EXPECT(got, want) expect((got), (want), __LINE__)

static void expect(const std::string& got, const std::string& want, int line) {
  check(got == want, ("got [" + got + "] want [" + want + "]").c_str(), line);
}

static uint32_t light() { return fakeLight; }
static int16_t temperature() { return fakeTemperature; }

static std::string frame(const std::string& payload) {
  char crc[8];
  snprintf(crc, sizeof crc, "*%04X", (unsigned)crc16(payload.data(), payload.size()));
  return payload + crc + "\r\n";
}

// Sends raw bytes and returns everything the reader answers.
static std::string raw(Reader& r, const std::string& bytes) {
  std::string out;
  char reply[kMaxFrame + 1];
  for (char c : bytes) out.append(reply, feedByte(r, c, reply));
  return out;
}

// Sends one payload in a good frame and returns the reply payload.
static std::string ask(Reader& r, const std::string& payload) {
  std::string out = raw(r, frame(payload));
  size_t star = out.find('*');
  if (star == std::string::npos) return "no reply";
  std::string body = out.substr(0, star);
  return out == frame(body) ? body : "bad reply frame";
}

static Reader ready() {
  Reader r;
  Sensors s = {light, temperature};
  readerInit(r, s);
  fakeTemperature = 245;
  fakeLight = 50000;
  takeBlank(r);
  return r;
}

static const std::string kBadCrc = "0,ERR,10,BAD_CRC*53E7\r\n";

static void testCrc() {
  CHECK(crc16("123456789", 9) == 0x29B1);
  // These two frames were worked out with Python's binascii.crc_hqx.
  Reader r = ready();
  EXPECT(raw(r, "1,IDN?*525A\r\n"), "1,OK,IDN,PR-96,1.0,SN0001*F1B7\r\n");
}

static void testCommands() {
  Reader r = ready();
  EXPECT(ask(r, "2,STATUS?"), "2,OK,STATUS,IDLE,24.5");
  fakeTemperature = -5;
  EXPECT(ask(r, "2,STATUS?"), "2,OK,STATUS,IDLE,-0.5");
  EXPECT(ask(r, "3,WAVELENGTH,450"), "3,OK,WAVELENGTH,450");
  EXPECT(ask(r, "3,WAVELENGTH,340"), "3,OK,WAVELENGTH,340");
  EXPECT(ask(r, "3,WAVELENGTH,750"), "3,OK,WAVELENGTH,750");
  fakeLight = 5000;
  EXPECT(ask(r, "4,READ,A1"), "4,OK,READ,A1,1.000");
  EXPECT(ask(r, "999,READ,H12"), "999,OK,READ,H12,1.000");
  fakeLight = 60000;  // brighter than the blank
  EXPECT(ask(r, "4,READ,A1"), "4,OK,READ,A1,0.000");
  fakeLight = 1;
  EXPECT(ask(r, "4,READ,A1"), "4,OK,READ,A1,4.000");
  EXPECT(ask(r, "5,RESET"), "5,OK,RESET");
  EXPECT(ask(r, "6,READ,A1"), "6,ERR,13,NOT_READY");
}

static void testAllWells() {
  Reader r = ready();
  ask(r, "1,WAVELENGTH,450");
  for (char row = 'A'; row <= 'H'; row++)
    for (int column = 1; column <= 12; column++) {
      std::string well = row + std::to_string(column);
      EXPECT(ask(r, "7,READ," + well), "7,OK,READ," + well + ",0.000");
    }
}

static void testAbsorbance() {
  CHECK(absorbanceMilli(50000, 50000) == 0);
  CHECK(absorbanceMilli(50000, 50001) == 0);
  CHECK(absorbanceMilli(50000, 25000) == 301);
  CHECK(absorbanceMilli(50000, 500) == 2000);
  CHECK(absorbanceMilli(65000, 1) == 4000);
  CHECK(absorbanceMilli(50000, 0) == 4000);
}

static void testUnknownCommand() {
  Reader r = ready();
  const char* bad[] = {"8,HELLO", "8,idn?", "8,IDN", "8,", "8", "8,,", "8, IDN?"};
  for (const char* p : bad) EXPECT(ask(r, p), "8,ERR,11,UNKNOWN_COMMAND");
}

static void testBadParameter() {
  Reader r = ready();
  const char* bad[] = {
      "9,IDN?,1", "9,STATUS?,", "9,RESET,1", "9,WAVELENGTH", "9,WAVELENGTH,",
      "9,WAVELENGTH,339", "9,WAVELENGTH,751", "9,WAVELENGTH,-450",
      "9,WAVELENGTH,450.0", "9,WAVELENGTH,65986", "9,WAVELENGTH,abc",
      "9,WAVELENGTH,450,1", "9,READ", "9,READ,", "9,READ,A0", "9,READ,A13",
      "9,READ,I1", "9,READ,a1", "9,READ,A01", "9,READ,A1,A2", "9,READ,A"};
  for (const char* p : bad) EXPECT(ask(r, p), "9,ERR,12,BAD_PARAMETER");
  EXPECT(ask(r, "9,READ,A1"), "9,ERR,13,NOT_READY");  // none of them set it
}

static void testHardwareFault() {
  Reader r = ready();
  ask(r, "1,WAVELENGTH,450");
  fakeLight = 0;  // loose wire or no light at all
  EXPECT(ask(r, "2,READ,A1"), "2,ERR,20,HARDWARE");
  fakeLight = 5000;
  EXPECT(ask(r, "3,READ,A1"), "3,ERR,20,HARDWARE");  // stays until RESET
  EXPECT(ask(r, "4,STATUS?"), "4,OK,STATUS,ERROR,24.5");
  ask(r, "5,RESET");
  EXPECT(ask(r, "6,STATUS?"), "6,OK,STATUS,IDLE,24.5");
  ask(r, "7,WAVELENGTH,450");
  EXPECT(ask(r, "8,READ,A1"), "8,OK,READ,A1,1.000");
  fakeLight = kSaturated;
  EXPECT(ask(r, "9,READ,A1"), "9,ERR,20,HARDWARE");

  const uint32_t badBlanks[] = {0, kMinBlank - 1, kSaturated};
  for (uint32_t blank : badBlanks) {
    r = ready();
    fakeLight = blank;
    takeBlank(r);
    fakeLight = 5000;
    ask(r, "1,WAVELENGTH,450");
    EXPECT(ask(r, "2,READ,A1"), "2,ERR,20,HARDWARE");
  }
}

static void testBadFrames() {
  Reader r = ready();
  const std::string bad[] = {
      "1,IDN?*525B\r\n", "1,IDN?*525a\r\n", "1,IDN?\r\n", "1,IDN?*525A\n",
      "1,IDN?*525A \r\n", "\r\n", "\n", "*\r\n", "*FFFF\r\n", "garbage\r\n",
      frame("IDN?"), frame("0,IDN?"), frame("1000,IDN?"), frame("01,IDN?"),
      frame("-1,IDN?"), frame(",IDN?"), frame("1,A*B"), frame("1,IDN?\t"),
      frame("1,IDN?\xC3\xA9"), frame(std::string("1,IDN?\0", 7))};
  for (const std::string& b : bad) EXPECT(raw(r, b), kBadCrc);
  EXPECT(ask(r, "2,RESET"), "2,OK,RESET");  // still works afterwards
}

static void testLength() {
  Reader r = ready();
  // 113 payload bytes + '*' + 4 CRC digits + "\r\n" = 120, the longest allowed.
  std::string longest = "1," + std::string(111, 'X');
  CHECK(frame(longest).size() == kMaxFrame);
  EXPECT(ask(r, longest), "1,ERR,11,UNKNOWN_COMMAND");
  EXPECT(raw(r, frame(longest + "X")), kBadCrc);
  EXPECT(raw(r, std::string(100000, 'X')), "");  // silent until the line ends
  EXPECT(raw(r, "\r\n"), kBadCrc);
  EXPECT(raw(r, frame("1,RESET") + frame("2,RESET")),
         frame("1,OK,RESET") + frame("2,OK,RESET"));
}

// Random bytes, and good frames with one byte changed.
static void testRandomInput() {
  srand(1);
  Reader r = ready();
  char reply[kMaxFrame + 1];
  bool wellFormed = true;
  for (int i = 0; i < 1000000; i++) {
    size_t n = feedByte(r, (char)(rand() % 256), reply);
    if (n > 0 && std::string(reply, n) != kBadCrc) wellFormed = false;
  }
  CHECK(wellFormed);
  raw(r, "\r\n");

  bool allRejected = true;
  const std::string good = frame("4,WAVELENGTH,450");
  for (size_t i = 0; i + 2 < good.size(); i++)
    for (int c = 0; c < 256; c++) {
      if ((char)c == good[i] || c == '\n') continue;
      std::string damaged = good;
      damaged[i] = (char)c;
      if (raw(r, damaged) != kBadCrc) allRejected = false;
    }
  CHECK(allRejected);
  EXPECT(ask(r, "5,READ,A1"), "5,ERR,13,NOT_READY");
}

int main() {
  testCrc();
  testCommands();
  testAllWells();
  testAbsorbance();
  testUnknownCommand();
  testBadParameter();
  testHardwareFault();
  testBadFrames();
  testLength();
  testRandomInput();
  printf("%d checks, %d failed\n", checks, failures);
  return failures ? 1 : 0;
}
