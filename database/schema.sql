-- One row for each plate, one row for each well that was read.
CREATE TABLE plate_runs (
    run_id         VARCHAR2(36)  PRIMARY KEY,
    model          VARCHAR2(40)  NOT NULL,
    serial_number  VARCHAR2(40)  NOT NULL,
    operator_name  VARCHAR2(100) NOT NULL,
    wavelength_nm  NUMBER(3)     NOT NULL CHECK (wavelength_nm BETWEEN 340 AND 750),
    started_at_utc TIMESTAMP(0)  NOT NULL
);

CREATE TABLE readings (
    run_id      VARCHAR2(36) NOT NULL REFERENCES plate_runs ON DELETE CASCADE,
    well        VARCHAR2(3)  NOT NULL CHECK (REGEXP_LIKE(well, '^[A-H]([1-9]|1[0-2])$')),
    absorbance  NUMBER(4,3)  NOT NULL CHECK (absorbance BETWEEN 0 AND 4),
    read_at_utc TIMESTAMP(0) NOT NULL,
    PRIMARY KEY (run_id, well)
);
