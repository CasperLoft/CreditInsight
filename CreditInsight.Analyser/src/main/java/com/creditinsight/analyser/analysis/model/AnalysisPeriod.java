package com.creditinsight.analyser.analysis.model;

import java.time.LocalDate;
import java.util.Objects;

/** The first and last date covered by the analysed transactions, both inclusive. */
public record AnalysisPeriod(LocalDate start, LocalDate end) {
    public AnalysisPeriod {
        Objects.requireNonNull(start, "start");
        Objects.requireNonNull(end, "end");
        if (end.isBefore(start)) {
            throw new IllegalArgumentException("end must not be before start");
        }
    }
}
