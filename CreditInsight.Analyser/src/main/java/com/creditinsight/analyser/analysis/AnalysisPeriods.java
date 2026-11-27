package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.model.AnalysisPeriod;
import com.creditinsight.analyser.analysis.model.Transaction;
import java.time.LocalDate;
import java.util.List;
import java.util.Objects;
import java.util.Optional;
import java.util.stream.Stream;

/** Works out which dates the analysed transactions cover. */
final class AnalysisPeriods {
    private AnalysisPeriods() {
    }

    /**
     * Dates each transaction by its booking date, else its transaction date, else its value date, and returns the
     * earliest and latest of those. Undated transactions are left out; empty when no transaction has a date.
     */
    static Optional<AnalysisPeriod> covering(List<Transaction> transactions) {
        List<LocalDate> dates = transactions.stream()
                .map(AnalysisPeriods::dateOf)
                .filter(Objects::nonNull)
                .toList();
        if (dates.isEmpty()) {
            return Optional.empty();
        }
        return Optional.of(new AnalysisPeriod(
                dates.stream().min(LocalDate::compareTo).orElseThrow(),
                dates.stream().max(LocalDate::compareTo).orElseThrow()));
    }

    private static LocalDate dateOf(Transaction transaction) {
        return Stream.of(transaction.bookingDate(), transaction.transactionDate(), transaction.valueDate())
                .filter(Objects::nonNull)
                .findFirst()
                .orElse(null);
    }
}
