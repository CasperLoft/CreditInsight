package com.creditinsight.analyser.input;

/** A raw provider response and its location in the stored input. */
public record ProviderPage(String accountId, int pageOrder, String rawJson) {}
