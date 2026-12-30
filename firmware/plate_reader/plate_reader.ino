// Arduino Uno: one light sensor speaking the plate reader protocol.
// Only pins and serial live here. The protocol is in protocol.cpp.
// Every well name reads the same single sensor.
#include "protocol.h"

const uint8_t kLightPin = A0;
const uint8_t kLampPin = 6;
const uint8_t kBlankButtonPin = 2;  // button to GND

Reader reader;

uint32_t readLight() {
  analogRead(kLightPin);  // throw one away after the ADC input changed
  uint32_t sum = 0;
  for (uint8_t i = 0; i < kSamples; i++) sum += analogRead(kLightPin);
  return sum;
}

// The ATmega328P's own temperature sensor. It measures the chip, not the
// sample, and can be about 10 C off without calibration.
int16_t readTemperatureTenths() {
  ADMUX = _BV(REFS1) | _BV(REFS0) | _BV(MUX3);  // 1.1 V reference, channel 8
  delay(20);                                    // let the reference settle
  ADCSRA |= _BV(ADSC);
  while (ADCSRA & _BV(ADSC)) {}
  int raw = ADC;
  analogRead(kLightPin);  // back to the 5 V reference
  delay(20);
  return (int16_t)((raw - 324.31) / 1.22 * 10.0);
}

void setup() {
  pinMode(kLampPin, OUTPUT);
  pinMode(kBlankButtonPin, INPUT_PULLUP);
  digitalWrite(kLampPin, HIGH);
  Serial.begin(115200);
  Sensors sensors = {readLight, readTemperatureTenths};
  readerInit(reader, sensors);
  delay(100);  // let the lamp settle
  takeBlank(reader);
}

void loop() {
  if (digitalRead(kBlankButtonPin) == LOW) takeBlank(reader);

  char reply[kMaxFrame + 1];
  while (Serial.available() > 0) {
    size_t n = feedByte(reader, (char)Serial.read(), reply);
    if (n > 0) Serial.write((const uint8_t*)reply, n);
  }
}
