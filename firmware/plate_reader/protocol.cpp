#include "protocol.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

enum ErrorCode {
  BAD_CRC = 10,
  UNKNOWN_COMMAND = 11,
  BAD_PARAMETER = 12,
  NOT_READY = 13,
  HARDWARE = 20
};

uint16_t crc16(const char* data, size_t length) {
  uint16_t crc = 0xFFFF;
  for (size_t i = 0; i < length; i++) {
    crc ^= (uint16_t)((uint16_t)(uint8_t)data[i] << 8);
    for (uint8_t bit = 0; bit < 8; bit++) {
      bool top = crc & 0x8000;
      crc = (uint16_t)(crc << 1);
      if (top) crc ^= 0x1021;
    }
  }
  return crc;
}

uint16_t absorbanceMilli(uint32_t blank, uint32_t light) {
  if (light >= blank) return 0;  // brighter than the blank
  if (light == 0) return 4000;
  float a = log10((float)blank / (float)light);
  if (a >= 4.0f) return 4000;
  return (uint16_t)(a * 1000.0f + 0.5f);
}

void readerInit(Reader& r, Sensors sensors) {
  memset(&r, 0, sizeof r);
  r.sensors = sensors;
}

void takeBlank(Reader& r) { r.blank = r.sensors.light(); }

// Adds "*CRC\r\n" to the payload already in `reply`.
static size_t finish(char* reply) {
  size_t n = strlen(reply);
  snprintf(reply + n, kMaxFrame + 1 - n, "*%04X\r\n", (unsigned)crc16(reply, n));
  return n + 7;
}

static size_t error(char* reply, unsigned seq, ErrorCode code) {
  const char* name = "HARDWARE";
  if (code == BAD_CRC) name = "BAD_CRC";
  if (code == UNKNOWN_COMMAND) name = "UNKNOWN_COMMAND";
  if (code == BAD_PARAMETER) name = "BAD_PARAMETER";
  if (code == NOT_READY) name = "NOT_READY";
  snprintf(reply, kMaxFrame + 1, "%u,ERR,%d,%s", seq, (int)code, name);
  return finish(reply);
}

// Reads 1 to 3 digits with no sign, space or leading zero. 0 means invalid.
static unsigned parseNumber(const char* s) {
  size_t n = strlen(s);
  if (n < 1 || n > 3 || s[0] == '0') return 0;
  unsigned value = 0;
  for (; *s; s++) {
    if (*s < '0' || *s > '9') return 0;
    value = value * 10 + (unsigned)(*s - '0');
  }
  return value;
}

static bool validWell(const char* s) {
  if (s[0] < 'A' || s[0] > 'H') return false;
  unsigned column = parseNumber(s + 1);
  return column >= 1 && column <= 12;
}

// Checks the characters and the CRC, then cuts the line down to its payload.
static bool unwrap(char* line, size_t length) {
  if (length < 6) return false;  // one payload byte, '*', four CRC digits
  size_t star = length - 5;
  for (size_t i = 0; i < length; i++) {
    if (line[i] < 0x20 || line[i] > 0x7E) return false;
    if ((line[i] == '*') != (i == star)) return false;
  }
  char expected[5];
  snprintf(expected, sizeof expected, "%04X", (unsigned)crc16(line, star));
  if (memcmp(expected, line + star + 1, 4) != 0) return false;
  line[star] = '\0';
  return true;
}

static size_t readWell(Reader& r, unsigned seq, const char* well, char* reply) {
  if (!validWell(well)) return error(reply, seq, BAD_PARAMETER);
  if (r.wavelength == 0) return error(reply, seq, NOT_READY);
  if (!r.fault) {
    uint32_t light = r.sensors.light();
    bool blankOk = r.blank >= kMinBlank && r.blank < kSaturated;
    // Zero light could be a very dark sample or a loose wire. We cannot tell,
    // so report a fault instead of a made-up number.
    if (blankOk && light > 0 && light < kSaturated) {
      unsigned a = absorbanceMilli(r.blank, light);
      // The Uno's snprintf has no %f, so print thousandths as two integers.
      snprintf(reply, kMaxFrame + 1, "%u,OK,READ,%s,%u.%03u", seq, well,
               a / 1000, a % 1000);
      return finish(reply);
    }
    r.fault = true;
  }
  return error(reply, seq, HARDWARE);
}

static size_t handleLine(Reader& r, char* line, size_t length, char* reply) {
  if (!unwrap(line, length)) return error(reply, 0, BAD_CRC);

  // Split "seq,command,argument" at the first two commas.
  char* command = strchr(line, ',');
  if (command) *command++ = '\0';
  unsigned seq = parseNumber(line);
  if (seq == 0) return error(reply, 0, BAD_CRC);
  if (!command) return error(reply, seq, UNKNOWN_COMMAND);
  char* arg = strchr(command, ',');
  if (arg) *arg++ = '\0';

  bool isIdn = strcmp(command, "IDN?") == 0;
  bool isStatus = strcmp(command, "STATUS?") == 0;
  bool isReset = strcmp(command, "RESET") == 0;
  bool isWavelength = strcmp(command, "WAVELENGTH") == 0;
  bool isRead = strcmp(command, "READ") == 0;

  if (!isIdn && !isStatus && !isReset && !isWavelength && !isRead)
    return error(reply, seq, UNKNOWN_COMMAND);
  // An extra field stays inside `arg` with its comma, so parsing rejects it.
  if ((arg != NULL) != (isWavelength || isRead))
    return error(reply, seq, BAD_PARAMETER);

  if (isRead) return readWell(r, seq, arg, reply);

  if (isIdn) {
    snprintf(reply, kMaxFrame + 1, "%u,OK,IDN,PR-96,1.0,SN0001", seq);
  } else if (isStatus) {
    int t = r.sensors.temperatureTenths();
    int size = t < 0 ? -t : t;
    snprintf(reply, kMaxFrame + 1, "%u,OK,STATUS,%s,%s%d.%d", seq,
             r.fault ? "ERROR" : "IDLE", t < 0 ? "-" : "", size / 10, size % 10);
  } else if (isReset) {
    r.wavelength = 0;
    r.fault = false;
    snprintf(reply, kMaxFrame + 1, "%u,OK,RESET", seq);
  } else {
    unsigned nm = parseNumber(arg);
    if (nm < 340 || nm > 750) return error(reply, seq, BAD_PARAMETER);
    r.wavelength = (uint16_t)nm;
    snprintf(reply, kMaxFrame + 1, "%u,OK,WAVELENGTH,%u", seq, nm);
  }
  return finish(reply);
}

size_t feedByte(Reader& r, char c, char* reply) {
  if (c != '\n') {
    if (r.length < sizeof r.line) r.line[r.length++] = c;
    else r.overlong = true;  // keep dropping bytes until the line ends
    return 0;
  }
  size_t length = r.length;
  bool ok = !r.overlong && length > 0 && r.line[length - 1] == '\r';
  r.length = 0;
  r.overlong = false;
  if (!ok) return error(reply, 0, BAD_CRC);
  return handleLine(r, r.line, length - 1, reply);
}
