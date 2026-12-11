package com.creditinsight.counterparties;

import java.time.Duration;
import java.util.List;

/** Provider boundary: only sanitized merchant text crosses it; positions stay local. */
interface MerchantLabelProvider {
    record Suggestion(String label, String confidence, String explanation) {}
    List<Suggestion> classify(List<String> merchants, Duration timeout) throws Exception;
}
