package com.creditinsight.analyser.input;

/** Indicates that the input cannot be converted into complete transactions. */
public class TransactionParsingException extends RuntimeException {
    public TransactionParsingException(String message) {
        super(message);
    }
}
