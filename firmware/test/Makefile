CXXFLAGS = -std=c++11 -g -Wall -Wextra -Werror -fsanitize=address,undefined -fno-sanitize-recover=all
SRC = ../plate_reader

test: test_protocol
	./test_protocol

test_protocol: test_protocol.cpp $(SRC)/protocol.cpp $(SRC)/protocol.h
	$(CXX) $(CXXFLAGS) -I$(SRC) -o $@ test_protocol.cpp $(SRC)/protocol.cpp

clean:
	rm -f test_protocol

.PHONY: test clean
