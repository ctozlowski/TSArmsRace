CC = clang
CFLAGS = -Wall -Wextra -O2 -dynamiclib -fPIC
# Build for both architectures so it works native or under Rosetta
ARCHS = -arch x86_64 -arch arm64
TARGET = libu6inject.dylib

all: $(TARGET)

$(TARGET): u6inject.c
	$(CC) $(CFLAGS) $(ARCHS) -o $@ $<

clean:
	rm -f $(TARGET)

.PHONY: all clean
