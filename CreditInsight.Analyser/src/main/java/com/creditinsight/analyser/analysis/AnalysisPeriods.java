package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.model.AnalysisPeriod;
import com.creditinsight.analyser.analysis.model.Transaction;
import java.time.LocalDate;
import java.util.List;
import java.util.Objects;
import java.util.Optional;

/** Works out which dates the analysed transactions cover. */
public final class AnalysisPeriods {
    private AnalysisPeriods() {
    }

    /**
     * Dates each transaction by its booking date, else its transaction date, else its value date, and returns the
     * earliest and latest of those. Undated transactions are left out; empty when no transaction has a date.
     */
    public static Optional<AnalysisPeriod> covering(List<Transaction> transactions) {
        List<LocalDate> dates = transactions.stream()
                .map(Transaction::date)
                .filter(Objects::nonNull)
                .toList();
        if (dates.isEmpty()) {
            return Optional.empty();
        }
        return Optional.of(new AnalysisPeriod(
                dates.stream().min(LocalDate::compareTo).orElseThrow(),
                dates.stream().max(LocalDate::compareTo).orElseThrow()));
    }
}
